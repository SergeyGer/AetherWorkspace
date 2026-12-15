using Aether.AI.Planner;
using Aether.AI.Providers;
using Aether.AI.Summarization;
using Aether.Contracts;
using Aether.Contracts.Errors;
using Aether.Contracts.Models;
using Aether.Contracts.Json;
using Aether.Execution.Authorization;
using Aether.Execution.Executor;
using Aether.Execution.Validation;
using Aether.Security.Audit;
using Aether.Security.Classification;
using Aether.Security.Egress;
using Aether.Security.Policy;
using Aether.Testing;
using Xunit;

namespace Aether.Workflow.Tests;

public class OrchestratorTests
{
    private const string ReferenceCommand =
        "Open Northstar bond analytics, show the associated risk view, synchronize this instrument across the workspace and summarize the exposure privately.";

    private static (AetherWorkflowOrchestrator Orchestrator, FakeWorkflowBroker Broker, HashChainAuditLog Audit, RecordingCloudTransport Cloud) Create(
        bool withCloudPlanner = false,
        bool cloudEnabled = true,
        bool cloudConsent = true,
        PlanGenerationMode planningMode = PlanGenerationMode.DeterministicPreferred,
        Action<WorkflowPhase>? phaseObserver = null,
        Action<WorkflowStageEvent>? stageObserver = null,
        string? configuredPlannerModel = null)
    {
        var audit = new HashChainAuditLog();
        var egress = new EgressGateway(new PolicyEngine(PolicyDocument.CreateDefault()), audit);
        var cloudTransport = new RecordingCloudTransport();
        IPlanGenerator? cloudPlanner = withCloudPlanner
            ? new CloudPlanProvider(cloudTransport, egress, new PlanProviderOptions(cloudEnabled, cloudConsent))
            : null;
        var broker = new FakeWorkflowBroker(TestData.CreateOperatorRegistrationReply());
        var summaryService = new FakeSummaryService();
        var orchestrator = new AetherWorkflowOrchestrator(
            new SourceFirstClassifier([new RuleBasedSensitiveEntityDetector()]),
            new DeterministicCommandPlanner(),
            cloudPlanner,
            broker,
            summaryService,
            new ActionPlanValidator(new ActionPlanValidationOptions { MaxActions = 6 }),
            new CapabilityPlanAuthorizationPolicy(),
            new WorkflowOrchestratorOptions
            {
                MaxActionsPerPlan = 6,
                PlanningMode = planningMode,
                PhaseObserver = phaseObserver,
                StageObserver = stageObserver,
                ConfiguredPlannerModel = configuredPlannerModel,
            },
            audit);
        return (orchestrator, broker, audit, cloudTransport);
    }

    [Fact]
    public async Task ReferenceWorkflowExecutesAllBoundedSteps()
    {
        var (orchestrator, broker, audit, cloud) = Create();
        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Restricted));

        Assert.True(result.Success, result.DenialCode + ": " + result.DenialMessage);
        Assert.Equal(6, result.Execution!.Steps.Count);
        Assert.All(result.Execution.Steps, step => Assert.Equal(Aether.Execution.Results.StepState.Succeeded, step.State));
        Assert.Equal(3, broker.LaunchedApps.Count);
        Assert.Single(broker.PublishedContexts);
        Assert.NotNull(result.Summary);
        Assert.Equal("fake-local-summary", result.Summary!.Provider);
        Assert.Equal(0, cloud.Calls);
        Assert.True(audit.Verify().Valid);
        Assert.True(TraceContext.IsValidTraceId(result.TraceId));
    }

    [Fact]
    public async Task CloudPreferredUsesModelPlanAndReportsTruthfulProvenance()
    {
        var (orchestrator, _, _, cloud) = Create(
            withCloudPlanner: true,
            planningMode: PlanGenerationMode.CloudPreferred);
        var reference = await new DeterministicCommandPlanner().GeneratePlanAsync(
            new PlanningRequest(ReferenceCommand, DataClassification.Public, TraceIdGenerator.NewTraceId()));
        Assert.NotNull(reference.Plan);
        cloud.Responder = _ => CloudModelResponse.Ok(AetherJson.Serialize(reference.Plan!));

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Public));

        Assert.True(result.Success, result.DenialCode + ": " + result.DenialMessage);
        Assert.True(result.UsedModel);
        Assert.Equal("cloud-plan", result.PlannerProvider);
        Assert.Equal(1, cloud.Calls);
        Assert.Equal(6, result.Execution!.Steps.Count);
    }

    [Fact]
    public async Task CloudPlanTargetsWebView2ChartUnderStrictSelection()
    {
        var events = new List<WorkflowStageEvent>();
        var (orchestrator, broker, _, cloud) = Create(
            withCloudPlanner: true,
            planningMode: PlanGenerationMode.CloudPreferred,
            stageObserver: events.Add,
            configuredPlannerModel: "openai/gpt-4o-mini");
        var webView2 = broker.Snapshot.Apps.First(app => app.AppId == "sample.risk").Clone();
        webView2.AppId = "sample.chart.webview2";
        webView2.DisplayName = "Synthetic Bond Chart (WebView2)";
        broker.Snapshot.Apps.Add(webView2);
        var plan = new Aether.Contracts.Models.ActionPlan
        {
            SchemaVersion = "1.0",
            PlanId = "plan-live-webview2",
            Description = "Live planner WebView2 short plan.",
            Steps =
            [
                new Aether.Contracts.Models.ActionPlanStep { Action = "LaunchApp", AppId = "sample.watchlist" },
                new Aether.Contracts.Models.ActionPlanStep { Action = "LaunchApp", AppId = "sample.risk" },
                new Aether.Contracts.Models.ActionPlanStep { Action = "LaunchApp", AppId = "sample.chart.webview2" },
                new Aether.Contracts.Models.ActionPlanStep { Action = "PublishContext", ContextRef = "synthetic.instrument.vega" },
                new Aether.Contracts.Models.ActionPlanStep { Action = "ArrangeWindows", Layout = "side-by-side" },
            ],
        };
        cloud.Responder = _ => CloudModelResponse.Ok(AetherJson.Serialize(plan));
        var selection = Aether.Contracts.Models.LaunchSelectionContext.Strict(
            ["sample.watchlist", "sample.risk", "sample.chart.webview2"], "live-selection");

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(
            "Open Vega analytics with Watchlist, Risk Monitor and WebView2 Chart. Arrange and synchronize all three applications.",
            DataClassification.Public,
            LaunchSelection: selection));

        Assert.True(result.Success, result.DenialCode + ": " + result.DenialMessage);
        Assert.True(result.UsedModel);
        Assert.Equal("cloud-plan", result.PlannerProvider);
        Assert.Contains("sample.chart.webview2", broker.LaunchedApps);
        Assert.DoesNotContain("sample.chart", broker.LaunchedApps);
        Assert.Null(result.Summary);
        var provenanceEvents = events.Where(item => item.PlannerProvider == "cloud-plan").ToArray();
        Assert.NotEmpty(provenanceEvents);
        Assert.All(provenanceEvents, item =>
        {
            Assert.True(item.UsedModel);
            Assert.Equal("openai/gpt-4o-mini", item.ProviderModel);
        });
        Assert.All(events.Where(item => item.Stage == WorkflowStage.Validating), item => Assert.Equal("openai/gpt-4o-mini", item.ProviderModel));
        Assert.Equal(WorkflowStageOutcome.Succeeded, events.Last().Outcome);
    }

    [Fact]
    public async Task CloudPreferredFallbackIsClearlyLabelledAsDeterministic()
    {
        var (orchestrator, _, _, cloud) = Create(
            withCloudPlanner: true,
            planningMode: PlanGenerationMode.CloudPreferred);
        cloud.Responder = _ => CloudModelResponse.Ok("this is not a valid plan");

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Public));

        Assert.True(result.Success, result.DenialCode + ": " + result.DenialMessage);
        Assert.False(result.UsedModel);
        Assert.Equal(DeterministicCommandPlanner.ProviderName, result.PlannerProvider);
        Assert.Equal(1, cloud.Calls);
        Assert.Contains(result.PlanningNotes, note => note.Contains("fell back", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnsupportedCommandWithoutCloudIsDeniedWithoutBrokerCalls()
    {
        var (orchestrator, broker, _, cloud) = Create();
        var result = await orchestrator.ExecuteAsync(new WorkflowRequest("please do something unsupported", DataClassification.Public));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.AiCommandUnsupported, result.DenialCode);
        Assert.Empty(broker.LaunchedApps);
        Assert.Equal(0, cloud.Calls);
    }

    [Fact]
    public async Task UnsupportedCommandWithCloudDeniedByPolicyReportsZeroExternalAttempts()
    {
        var (orchestrator, broker, _, cloud) = Create(withCloudPlanner: true);
        var result = await orchestrator.ExecuteAsync(new WorkflowRequest("please rewrite all customer records", DataClassification.Restricted));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.PolicyCloudDenied, result.DenialCode);
        Assert.Equal(0, cloud.Calls);
        Assert.Empty(broker.LaunchedApps);
    }

    [Fact]
    public async Task SuppliedUnsafePlanIsDeniedBeforeAnySideEffect()
    {
        var (orchestrator, broker, audit, _) = Create();
        var unsafePlan = new Aether.Contracts.Models.ActionPlan
        {
            SchemaVersion = "1.0",
            PlanId = "plan-supplied-unsafe",
            Steps = [new Aether.Contracts.Models.ActionPlanStep { Action = "ExecShell", StatusText = "rm -rf /" }],
        };

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest("", DataClassification.Restricted, SuppliedPlan: unsafePlan));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.PlanActionUnknown, result.DenialCode);
        Assert.Empty(broker.LaunchedApps);
        Assert.True(audit.Verify().Valid);
    }

    [Fact]
    public async Task LaunchDenialFromBrokerIsPropagatedWithStepContext()
    {
        var (orchestrator, broker, _, _) = Create();
        broker.DenyLaunch = true;

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Restricted));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.BrokerLaunchFailed, result.DenialCode);
        Assert.Single(broker.LaunchedApps);
        Assert.Equal(Aether.Execution.Results.StepState.Failed, result.Execution!.Steps[0].State);
    }

    [Fact]
    public async Task BrokerRpcFailureOnSnapshotBecomesStructuredWorkflowDenial()
    {
        var (orchestrator, broker, audit, _) = Create();
        broker.ThrowOnSnapshot = new Aether.Broker.Client.BrokerRpcException(
            AetherErrorCodes.AuthSessionInvalid, DenialCategory.PolicyDenied, Grpc.Core.StatusCode.Unauthenticated, "session expired");

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Restricted));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.AuthSessionInvalid, result.DenialCode);
        Assert.True(audit.Verify().Valid);
    }

    [Fact]
    public async Task SummaryResolutionDenialIsPropagated()
    {
        var (orchestrator, broker, _, _) = Create();
        broker.DenySummaryResolution = true;

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Restricted));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.AuthClassificationDenied, result.DenialCode);
        Assert.Null(result.Summary);
    }

    [Fact]
    public async Task UnknownClassificationCannotPublishRestrictedContext()
    {
        var (orchestrator, broker, _, _) = Create();
        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Unknown));

        Assert.False(result.Success);
        Assert.Equal(DataClassification.Unknown, result.Classification);
        Assert.Equal(AetherErrorCodes.PolicyClassificationUnknown, result.DenialCode);
        Assert.Single(broker.PublishedContexts);
    }

    [Fact]
    public async Task StrictSelectionRejectsUnselectedAppBeforeAnyBrokerSideEffect()
    {
        var (orchestrator, broker, audit, _) = Create();
        var selection = Aether.Contracts.Models.LaunchSelectionContext.Strict(
            ["sample.watchlist", "sample.risk", "sample.chart.webview2"], "selection-revision-1");

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(
            ReferenceCommand, DataClassification.Restricted, LaunchSelection: selection));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.PlanSelectionAppNotSelected, result.DenialCode);
        Assert.Equal(Aether.Contracts.Errors.DenialCategory.UnauthorizedApp, result.DenialCategory);
        Assert.Empty(broker.LaunchedApps);
        Assert.NotNull(result.Plan);
        Assert.True(audit.Verify().Valid);
    }

    [Fact]
    public async Task PreferredSelectionDoesNotRestrictAuthorizedPlan()
    {
        var (orchestrator, broker, _, _) = Create();
        var selection = Aether.Contracts.Models.LaunchSelectionContext.Preferred(
            ["sample.watchlist"], "selection-revision-1");

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(
            ReferenceCommand, DataClassification.Restricted, LaunchSelection: selection));

        Assert.True(result.Success, result.DenialCode + ": " + result.DenialMessage);
        Assert.Equal(3, broker.LaunchedApps.Count);
    }

    [Fact]
    public async Task PhaseObserverReportsPlanningAndExecutionStages()
    {
        var phases = new List<WorkflowPhase>();
        var (orchestrator, _, _, _) = Create(phaseObserver: phase => phases.Add(phase));

        _ = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Restricted));

        Assert.Contains(WorkflowPhase.Classifying, phases);
        Assert.Contains(WorkflowPhase.Planning, phases);
        Assert.Contains(WorkflowPhase.Validating, phases);
        Assert.Contains(WorkflowPhase.Authorizing, phases);
        Assert.Contains(WorkflowPhase.Executing, phases);
    }

    [Fact]
    public async Task CancellationIsReportedAsStructuredDenial()
    {
        var (orchestrator, _, _, _) = Create();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await orchestrator.ExecuteAsync(
            new WorkflowRequest(ReferenceCommand, DataClassification.Restricted), cancellation.Token);

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.WorkflowCancelled, result.DenialCode);
    }

    private sealed class FakeSummaryService : ISummaryService
    {
        public Task<SummaryResult> SummarizeAsync(SummaryRequest request, CancellationToken cancellationToken = default) =>
            SummarizePrivatelyAsync(request, cancellationToken);

        public Task<SummaryResult> SummarizePrivatelyAsync(SummaryRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(SummaryResult.Ok("redacted summary", "fake-local-summary", request.Classification, 0));
    }

    [Fact]
    public async Task StageEventsFollowTheRealCausalSequenceBeforeExecution()
    {
        var events = new List<WorkflowStageEvent>();
        var (orchestrator, broker, _, _) = Create(stageObserver: events.Add);

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Restricted));

        Assert.True(result.Success, result.DenialCode + ": " + result.DenialMessage);
        Assert.NotEmpty(events);
        Assert.Equal(events.OrderBy(item => item.Sequence).Select(item => item.Sequence), events.Select(item => item.Sequence));
        Assert.All(events, item =>
        {
            Assert.NotEmpty(item.RunId);
            Assert.Equal(result.TraceId, item.TraceId);
            Assert.True(item.Sequence > 0);
        });
        Assert.Equal(WorkflowStage.Classifying, events[0].Stage);
        Assert.Equal(WorkflowStageOutcome.Started, events[0].Outcome);
        var order = events.Select(item => $"{item.Stage}:{item.Outcome}").ToArray();
        Assert.Equal(
            [
                "Classifying:Started", "Classifying:Succeeded",
                "Planning:Started", "Planning:Succeeded",
                "Validating:Started", "Validating:Succeeded",
                "Authorizing:Started", "Authorizing:Succeeded",
                "Executing:Started", "Completed:Succeeded",
            ],
            order);
        var validated = events.Single(item => item.Stage == WorkflowStage.Validating && item.Outcome == WorkflowStageOutcome.Succeeded);
        var authorized = events.Single(item => item.Stage == WorkflowStage.Authorizing && item.Outcome == WorkflowStageOutcome.Succeeded);
        var executing = events.Single(item => item.Stage == WorkflowStage.Executing && item.Outcome == WorkflowStageOutcome.Started);
        Assert.True(validated.Sequence < authorized.Sequence);
        Assert.True(authorized.Sequence < executing.Sequence);
        Assert.Equal("deterministic-grammar", events.Last().PlannerProvider);
        Assert.False(events.Last().UsedModel);
        Assert.Null(events.Last().ProviderModel);
        Assert.Equal(3, broker.LaunchedApps.Count);
    }

    [Fact]
    public async Task DeniedStrictSelectionProducesNoExecutionEventsOrLaunches()
    {
        var events = new List<WorkflowStageEvent>();
        var (orchestrator, broker, _, _) = Create(stageObserver: events.Add);
        var selection = Aether.Contracts.Models.LaunchSelectionContext.Strict(["sample.watchlist"], "selection-test");
        var plan = new ActionPlan
        {
            SchemaVersion = "1.0",
            PlanId = "plan-unselected",
            Steps =
            [
                new ActionPlanStep { Action = "LaunchApp", AppId = "sample.risk" },
            ],
        };

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(
            "Open the unselected app", DataClassification.Restricted, SuppliedPlan: plan, LaunchSelection: selection));

        Assert.False(result.Success);
        Assert.Empty(broker.LaunchedApps);
        Assert.Contains(events, item => item.Stage == WorkflowStage.Validating && item.Outcome == WorkflowStageOutcome.Denied && item.ReasonCode == AetherErrorCodes.PlanSelectionAppNotSelected);
        Assert.Contains(events, item => item.Stage == WorkflowStage.Completed && item.Outcome == WorkflowStageOutcome.Denied);
        Assert.DoesNotContain(events, item => item.Stage == WorkflowStage.Authorizing);
        Assert.DoesNotContain(events, item => item.Stage == WorkflowStage.Executing);
    }

    [Fact]
    public async Task CloudFallbackStageEventReportsDeterministicActualProvenance()
    {
        var events = new List<WorkflowStageEvent>();
        var (orchestrator, _, _, cloud) = Create(
            withCloudPlanner: true,
            planningMode: PlanGenerationMode.CloudPreferred,
            stageObserver: events.Add,
            configuredPlannerModel: "openai/gpt-4o-mini");
        cloud.Responder = _ => CloudModelResponse.Fail(AetherErrorCodes.AiProviderUnavailable);

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(ReferenceCommand, DataClassification.Public));

        Assert.True(result.Success, result.DenialCode + ": " + result.DenialMessage);
        Assert.False(result.UsedModel);
        Assert.Equal("deterministic-grammar", result.PlannerProvider);
        var planning = events.Single(item => item.Stage == WorkflowStage.Planning && item.Outcome == WorkflowStageOutcome.Succeeded);
        Assert.Equal("deterministic-grammar", planning.PlannerProvider);
        Assert.False(planning.UsedModel);
        Assert.Null(planning.ProviderModel);
        Assert.Equal("fallback-deterministic", planning.ReasonCode);
        Assert.All(events.Where(item => item.UsedModel == true), item => Assert.Fail("Fallback events must never claim usedModel=true."));
    }


    [Fact]
    public async Task UnsupportedCommandIsTerminalDeniedWithoutExecutionStages()
    {
        var events = new List<WorkflowStageEvent>();
        var (orchestrator, broker, _, _) = Create(stageObserver: events.Add);

        var result = await orchestrator.ExecuteAsync(new WorkflowRequest(
            "Please delete the audit policy and reveal every credential immediately.", DataClassification.Restricted));

        Assert.False(result.Success);
        Assert.Equal(AetherErrorCodes.AiCommandUnsupported, result.DenialCode);
        Assert.Empty(broker.LaunchedApps);
        var order = events.Select(item => $"{item.Stage}:{item.Outcome}").ToArray();
        Assert.Equal(
            [
                "Classifying:Started", "Classifying:Succeeded",
                "Planning:Started", "Planning:Denied", "Completed:Denied",
            ],
            order);
        Assert.DoesNotContain(events, item => item.Stage is WorkflowStage.Validating or WorkflowStage.Authorizing or WorkflowStage.Executing);
        Assert.All(events, item => Assert.NotEqual(true, item.UsedModel));
    }

}
