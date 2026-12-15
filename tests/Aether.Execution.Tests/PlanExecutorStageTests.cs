using Aether.Contracts;
using Aether.Contracts.Errors;
using Aether.Contracts.Models;
using Aether.Execution.Actions;
using Aether.Execution.Authorization;
using Aether.Execution.Executor;
using Aether.Execution.Results;
using Aether.Execution.Validation;
using Aether.Security.Audit;
using Aether.Testing;
using Xunit;

namespace Aether.Execution.Tests;

public class PlanExecutorStageTests
{
    private sealed class OrderingHandler : IActionHandler
    {
        private readonly List<string> _order;
        public OrderingHandler(List<string> order) => _order = order;
        public ActionKind Kind => ActionKind.ShowStatus;
        public int Calls { get; private set; }
        public Task<HandlerResult> ExecuteAsync(ActionExecutionRequest request, CancellationToken cancellationToken = default)
        {
            Calls++;
            _order.Add("handler-invoked");
            return Task.FromResult(HandlerResult.Ok());
        }

        public Task<CompensationResult> CompensateAsync(ActionExecutionRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(CompensationResult.Succeeded());
    }

    private static (PlanExecutor Executor, OrderingHandler Handler, List<string> Order, List<ExecutionStageSignal> Signals) Create()
    {
        var order = new List<string>();
        var signals = new List<ExecutionStageSignal>();
        var handler = new OrderingHandler(order);
        var handlers = new Dictionary<ActionKind, IActionHandler> { [ActionKind.ShowStatus] = handler };
        var options = new ExecutionOptions
        {
            MaxActionsPerPlan = 6,
            StageObserver = signal =>
            {
                signals.Add(signal);
                order.Add($"{signal.Stage}:{signal.Outcome}");
            },
        };
        var executor = new PlanExecutor(
            new ActionPlanValidator(new ActionPlanValidationOptions { MaxActions = 6 }),
            new CapabilityPlanAuthorizationPolicy(),
            handlers,
            new HashChainAuditLog(),
            options,
            TimeProvider.System);
        return (executor, handler, order, signals);
    }

    private static ActionPlan Plan(string action = "ShowStatus", string? appId = null) => new()
    {
        SchemaVersion = "1.0",
        PlanId = "plan-stage-test",
        Steps = [new ActionPlanStep { Action = action, StatusText = action == "ShowStatus" ? "ok" : null, AppId = appId }],
    };

    [Fact]
    public async Task ValidationAndWholePlanAuthorizationPrecedeFirstHandlerInvocation()
    {
        var (executor, handler, order, signals) = Create();
        var result = await executor.ExecuteAsync(Plan(), TestData.CreatePlanCatalog(), TestData.OperatorGrant(), TraceContext.NewRoot());

        Assert.True(result.Succeeded);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(
            [
                "Validating:Started", "Validating:Succeeded",
                "Authorizing:Started", "Authorizing:Succeeded",
                "Executing:Started", "handler-invoked",
            ],
            order);
        Assert.Equal(1, order.Count(entry => entry == "handler-invoked"));
        Assert.All(signals, signal => Assert.Equal("plan-stage-test", signal.PlanId));
        var validated = signals.Single(signal => signal.Stage == WorkflowStage.Validating && signal.Outcome == WorkflowStageOutcome.Succeeded);
        var authorized = signals.Single(signal => signal.Stage == WorkflowStage.Authorizing && signal.Outcome == WorkflowStageOutcome.Succeeded);
        var executing = signals.Single(signal => signal.Stage == WorkflowStage.Executing && signal.Outcome == WorkflowStageOutcome.Started);
        Assert.True(validated.ObservedUtc <= authorized.ObservedUtc);
        Assert.True(authorized.ObservedUtc <= executing.ObservedUtc);
    }

    [Fact]
    public async Task InvalidPlanProducesZeroHandlersAndNoAuthorizationOrExecutionEvents()
    {
        var (executor, handler, order, signals) = Create();
        var result = await executor.ExecuteAsync(
            Plan("LaunchApp", "unregistered.app"), TestData.CreatePlanCatalog(), TestData.OperatorGrant(), TraceContext.NewRoot());

        Assert.False(result.Succeeded);
        Assert.Equal(0, handler.Calls);
        Assert.Contains(signals, signal => signal.Stage == WorkflowStage.Validating && signal.Outcome == WorkflowStageOutcome.Denied);
        Assert.DoesNotContain(signals, signal => signal.Stage == WorkflowStage.Authorizing);
        Assert.DoesNotContain(signals, signal => signal.Stage == WorkflowStage.Executing);
        Assert.DoesNotContain("handler-invoked", order);
    }

    [Fact]
    public async Task MissingCapabilityDeniesAtWholePlanAuthorizationBeforeHandlers()
    {
        var (executor, handler, order, signals) = Create();
        var grant = TestData.OperatorGrant() with
        {
            Capabilities = new HashSet<string>(StringComparer.Ordinal) { "context.read" },
        };
        var result = await executor.ExecuteAsync(Plan(), TestData.CreatePlanCatalog(), grant, TraceContext.NewRoot());

        Assert.False(result.Succeeded);
        Assert.Equal(AetherErrorCodes.AuthCapabilityMissing, result.DenialCode);
        Assert.Equal(0, handler.Calls);
        Assert.Contains(signals, signal => signal.Stage == WorkflowStage.Validating && signal.Outcome == WorkflowStageOutcome.Succeeded);
        Assert.Contains(signals, signal => signal.Stage == WorkflowStage.Authorizing && signal.Outcome == WorkflowStageOutcome.Denied);
        Assert.DoesNotContain(signals, signal => signal.Stage == WorkflowStage.Executing);
        Assert.DoesNotContain("handler-invoked", order);
    }
}
