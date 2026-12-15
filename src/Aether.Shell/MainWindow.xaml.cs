using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Aether.AI.Planner;
using Aether.AI.Providers;
using Aether.AI.Summarization;
using Aether.Broker.Client;
using Aether.Contracts;
using Aether.Contracts.Broker;
using Aether.Contracts.Instructions;
using Aether.Contracts.Models;
using Aether.Contracts.Models.Diagnostics;
using Aether.Execution.Authorization;
using Aether.Execution.Executor;
using Aether.Execution.Results;
using Aether.Execution.Validation;
using Aether.Security.Audit;
using Aether.Security.Classification;
using Aether.Security.Diagnostics;
using Aether.Security.Egress;
using Aether.Security.Policy;
using Aether.Security.Secrets;
using Aether.Shell.Core;
using Aether.Workflow;

namespace Aether.Shell;

/// <summary>
/// Minimal WPF shell: command bar, visible backend/consent/classification state,
/// cancel action, per-step status and a redacted trace/audit view. The shell holds
/// no authoritative policy logic; authorization and execution are delegated to the
/// deterministic executor and broker.
/// </summary>
public partial class MainWindow : Window
{
    private readonly ObservableCollection<StepRow> _steps = [];
    private readonly ObservableCollection<InspectorRow> _inspector = [];
    private readonly ObservableCollection<AppRow> _apps = [];
    private readonly Dictionary<string, int> _lastExecutionPids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _lastKnownPids = new(StringComparer.Ordinal);
    private readonly RuntimeRefreshCoordinator _runtimeCoordinator = new();
    private readonly object _stageEventsGate = new();
    private readonly List<WorkflowStageEvent> _stageEvents = [];
    private readonly DispatcherTimer _runtimeTimer;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private CancellationTokenSource? _runtimeRefreshCts;
    private bool _runtimeRefreshInFlight;
    private bool _reconnectInFlight;
    private RuntimeProjection _runtimeProjection = RuntimeProjection.Empty(DateTimeOffset.UtcNow);
    private string? _lastRunConfigurationKey;
    private string? _runConfigurationHint;
    private string? _runProviderModelLabel;
    private static readonly TimeSpan RuntimeStaleAfter = TimeSpan.FromSeconds(3);
    private readonly InstructionTemplateStore _instructionStore = new();
    private List<InstructionTemplate> _templates = [];
    private string? _activeTemplateId;
    private bool _suppressTemplateSelection;
    private bool _catalogInitialized;
    private readonly HashChainAuditLog _auditSink = new();
    private BrokerClient? _client;
    private BrokerEndpointInfo? _endpoint;
    private AetherWorkflowOrchestrator? _orchestrator;
    private CancellationTokenSource? _runCancellation;
    private bool _running;
    private WorkflowResult? _lastResult;
    private readonly UiFrameTelemetry _uiTelemetry = new();
    private UiTelemetrySnapshot? _lastTelemetry;

    public MainWindow()
    {
        InitializeComponent();
        if (Environment.GetEnvironmentVariable("AETHER_DEMO_EMPTY_INSTRUCTION") == "1")
        {
            // Demo capture only: start with an empty Instruction so the recording can show the
            // operator typing it from the first visible frame. Normal Shell startup keeps the
            // documented default reference command for UI tests/users.
            CommandBox.Text = string.Empty;
            InstructionTitleBox.Text = string.Empty;
        }

        StepsList.ItemsSource = _steps;
        InspectorList.ItemsSource = _inspector;
        AppsGrid.ItemsSource = _apps;
        Loaded += OnLoaded;
        Closed += OnClosed;
        _runtimeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _runtimeTimer.Tick += OnRuntimeTimerTick;
        UpdateConfigurationHint();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        LoadInstructionTemplates();
        try
        {
            _endpoint = LoadEndpoint();
            BackendModeText.Text = $"{_endpoint.Transport} (local IPC only)";
            await ConnectAsync();
            await RefreshApplicationsAsync(announce: true);
            _runtimeTimer.Start();
            UpdateConfigurationHint();
        }
        catch (Exception exception)
        {
            BackendModeText.Text = "unavailable";
            AppendStatus("Shell could not connect to the local broker: " + exception.Message);
            AppendStatus("Start Aether.BrokerApp first, or set AETHER_ENDPOINT_FILE to the handshake file path.");
        }
    }

    private async Task ConnectAsync(bool announce = true)
    {
        if (_endpoint is null)
        {
            throw new InvalidOperationException("Broker endpoint is not configured.");
        }

        if (_client is not null)
        {
            try
            {
                await _client.DisposeAsync();
            }
            catch
            {
                // Replacing a failed client is best-effort; the new registration is authoritative.
            }
        }

        _client = new BrokerClient(BrokerChannelFactory.CreateChannel(_endpoint.Transport, _endpoint.Endpoint));
        await _client.RegisterAsync(_endpoint.OperatorAppId, _endpoint.OperatorToken, "shell-wpf-" + Environment.ProcessId);
        _orchestrator = BuildOrchestrator(_client, DeterministicCommandPlanner.DefaultChartAppId);
        if (announce)
        {
            AppendStatus($"Registered with broker as { _endpoint.OperatorAppId} (session expiry follows broker policy).");
        }
    }

    private async Task<bool> TryReconnectAsync()
    {
        if (_client is null || _reconnectInFlight)
        {
            return false;
        }

        _reconnectInFlight = true;
        try
        {
            await ConnectAsync(announce: false);
            AppendStatus("Reconnected to the local broker; refreshing authoritative application state.");
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            _reconnectInFlight = false;
        }
    }

    private static ICloudModelTransport CreateCloudTransport(ModelProviderSettings settings)
    {
        // Match the headless provider resolution: OPENAI_* by default, GEMINI_* for Gemini, with the
        // generic AETHER_CLOUD_* names still accepted as endpoint/model fallbacks by the adapter.
        var secrets = SecretProviderFactory.Create();
        return settings.ProviderId == "gemini"
            ? new GeminiCloudModelTransport(
                secrets,
                baseUrl: settings.ReadEndpoint(),
                model: settings.Model,
                apiKeyEnvironmentVariable: settings.ApiKeyEnvironmentVariable)
            : new HttpCloudModelTransport(
                secrets,
                endpoint: settings.ReadEndpoint(),
                modelId: settings.Model,
                apiKeyEnvironmentVariable: settings.ApiKeyEnvironmentVariable);
    }

    private AetherWorkflowOrchestrator BuildOrchestrator(
        BrokerClient client,
        string chartAppId,
        Action<WorkflowPhase>? phaseObserver = null,
        Action<WorkflowStageEvent>? stageObserver = null)
    {
        var policy = PolicyDocument.CreateDefault().EnsureValid();
        var policyEngine = new PolicyEngine(policy);
        var egressGateway = new EgressGateway(policyEngine, _auditSink);
        var detector = new RuleBasedSensitiveEntityDetector();
        var classifier = new SourceFirstClassifier([detector]);
        var providerCatalog = ModelProviderCatalog.FromEnvironment();
        var summarySettings = providerCatalog.Summarization;
        ISummaryProvider localSummary = summarySettings.ProviderId == "local" && summarySettings.IsValid
            ? new LocalModelSummaryProvider(
                new LoopbackLocalModelTransport(summarySettings.ReadEndpoint(), summarySettings.Model),
                egressGateway)
            : new LocalDeterministicSummaryProvider(detector);
        ISummaryProvider? cloudSummary = summarySettings.IsCloud
            && summarySettings.IsValid
            && CloudConsentCheck.IsChecked == true
                ? new CloudSummaryProvider(
                    CreateCloudTransport(summarySettings),
                    egressGateway,
                    new PlanProviderOptions(CloudEnabled: true, CloudConsentGranted: true))
                : null;
        var summaryService = new SummaryService(
            localSummary,
            cloudSummary,
            cloudSummary is null ? SummaryServiceOptions.LocalOnly : new SummaryServiceOptions(PreferCloudForPublic: true));
        var validator = new ActionPlanValidator(new ActionPlanValidationOptions { MaxActions = 6 });
        var options = new WorkflowOrchestratorOptions
        {
            MaxActionsPerPlan = 6,
            PlanningMode = PlannerCombo.SelectedIndex == 1
                ? PlanGenerationMode.CloudPreferred
                : PlanGenerationMode.DeterministicPreferred,
            Execution = new ExecutionOptions { MaxActionsPerPlan = 6, StepTimeout = TimeSpan.FromSeconds(20) },
            PhaseObserver = phaseObserver,
            StageObserver = stageObserver,
            ConfiguredPlannerModel = PlannerCombo.SelectedIndex == 1
                && providerCatalog.Planner.IsValid
                && providerCatalog.Planner.ProviderId != "deterministic"
                    ? $"{providerCatalog.Planner.ProviderId}/{providerCatalog.Planner.Model}"
                    : null,
        };

        IPlanGenerator? modelPlanner = null;
        if (PlannerCombo.SelectedIndex == 1)
        {
            var plannerSettings = providerCatalog.Planner;
            if (plannerSettings.ProviderId == "local" && plannerSettings.IsValid)
            {
                modelPlanner = new LocalModelPlanProvider(
                    new LoopbackLocalModelTransport(),
                    egressGateway);
            }
            else if (plannerSettings.IsCloud
                     && plannerSettings.IsValid
                     && CloudConsentCheck.IsChecked == true)
            {
                modelPlanner = new CloudPlanProvider(
                    CreateCloudTransport(plannerSettings),
                    egressGateway,
                    new PlanProviderOptions(CloudEnabled: true, CloudConsentGranted: true));
            }
        }

        return new AetherWorkflowOrchestrator(
            classifier,
            new DeterministicCommandPlanner(chartAppId),
            modelPlanner,
            new BrokerClientWorkflowBroker(client),
            summaryService,
            validator,
            new CapabilityPlanAuthorizationPolicy(),
            options,
            _auditSink);
    }

    private async void OnRunClick(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            return;
        }

        if (_client is null)
        {
            try
            {
                await ConnectAsync();
            }
            catch (Exception exception)
            {
                AppendStatus("Cannot run: broker connection failed: " + exception.Message);
                return;
            }
        }

        if (_client is null)
        {
            return;
        }

        var selectedAppIds = _apps
            .Where(app => app.IsSelected && app.Launchable)
            .Select(app => app.AppId)
            .ToArray();
        var chartAppId = selectedAppIds.Contains(DeterministicCommandPlanner.WebView2ChartAppId, StringComparer.Ordinal)
                         && !selectedAppIds.Contains(DeterministicCommandPlanner.DefaultChartAppId, StringComparer.Ordinal)
            ? DeterministicCommandPlanner.WebView2ChartAppId
            : DeterministicCommandPlanner.DefaultChartAppId;
        var selectionMode = SelectionModeCombo.SelectedIndex == 1
            ? LaunchSelectionMode.Strict
            : LaunchSelectionMode.Preferred;
        var revision = DateTimeOffset.UtcNow.UtcTicks.ToString(CultureInfo.InvariantCulture);
        var launchSelection = new LaunchSelectionContext(selectionMode, new HashSet<string>(selectedAppIds, StringComparer.Ordinal), revision);

        if (!DataClassificationExtensions.TryParseWire(SelectedClassification(), out var classification))
        {
            classification = DataClassification.Unknown;
        }

        var configuration = CurrentPlannerConfiguration();
        var configurationHint = PlannerStatus.DescribeConfiguration(configuration);
        var plannerSettings = ModelProviderCatalog.FromEnvironment().Planner;
        var runProviderModel = PlannerCombo.SelectedIndex == 1
            && plannerSettings.IsValid
            && plannerSettings.ProviderId != "deterministic"
                ? $"{plannerSettings.ProviderId}/{plannerSettings.Model}"
                : null;
        _runConfigurationHint = configurationHint;
        _runProviderModelLabel = runProviderModel;
        _lastRunConfigurationKey = ConfigurationKey(configuration);

        lock (_stageEventsGate)
        {
            _stageEvents.Clear();
        }

        void OnStage(WorkflowStageEvent stageEvent)
        {
            lock (_stageEventsGate)
            {
                _stageEvents.Add(stageEvent);
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                RenderTimeline(completed: false);
            }));
        }

        // Requested configuration is displayed separately; actual run provenance comes from the
        // planner/executor result and stage events below. Rebuild per run from current UI state.
        _orchestrator = BuildOrchestrator(
            _client,
            chartAppId,
            phase => Dispatcher.BeginInvoke(new Action(() => PhaseText.Text = phase.ToString().ToUpperInvariant())),
            OnStage);

        _lastResult = null;
        _lastExecutionPids.Clear();
        SetRunningState(true);
        _steps.Clear();
        _inspector.Clear();
        SummaryBox.Text = string.Empty;
        PlanPreviewBox.Text = string.Empty;
        PlanPreviewLabel.Text = "Planning…";
        TimelineBox.Text = "Waiting for stage events…";
        TimelineLabel.Text = "Live stage events (read-only; timestamps are actual boundaries).";
        TraceBox.Text = string.Empty;
        StatusBox.Text = string.Empty;
        if (_lastTelemetry is not null)
        {
            RenderTelemetry(_lastTelemetry);
        }

        AppendStatus("Run context: " + configurationHint + "; selection=" + selectionMode +
                     $"; allowedApps=[{string.Join(", ", selectedAppIds.Order(StringComparer.Ordinal))}].");
        RenderProcessDetails();
        PhaseText.Text = WorkflowPhase.Classifying.ToString().ToUpperInvariant();
        _runCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _uiTelemetry.Start();
        UiTelemetryText.Text = "ui telemetry: capturing…";
        try
        {
            var request = new WorkflowRequest(CommandBox.Text, classification, LaunchSelection: launchSelection);
            var result = await _orchestrator.ExecuteAsync(request, _runCancellation.Token);
            _lastTelemetry = _uiTelemetry.Stop(result.DurationMs);
            CaptureWorkflowProcessIds(result);
            // Always reconcile against authoritative broker state after the terminal outcome;
            // execution-result PIDs are historical evidence and never substitute for health.
            await RefreshApplicationsAsync();
            RenderProcessDetails(result);
            RenderTimeline(completed: true);
            PhaseText.Text = TerminalPhase(result);
            RenderPlanPreview(result);
            RenderResult(result);
            WriteTelemetryIfConfigured(result, _lastTelemetry);
        }
        catch (OperationCanceledException)
        {
            PhaseText.Text = "CANCELLED";
            AppendStatus("Workflow cancelled by the operator.");
            await RefreshApplicationsAsync();
            RenderProcessDetails();
            RenderTimeline(completed: true);
        }
        catch (Exception exception)
        {
            PhaseText.Text = "FAILED";
            AppendStatus("Workflow failed: " + exception.Message);
            await RefreshApplicationsAsync();
            RenderProcessDetails();
        }
        finally
        {
            _lastTelemetry ??= _uiTelemetry.Stop(0);
            RenderTelemetry(_lastTelemetry);
            SetRunningState(false);
            _runCancellation?.Dispose();
            _runCancellation = null;
        }
    }

    private async Task RefreshApplicationsAsync(bool announce = false)
    {
        if (_client is null)
        {
            return;
        }

        var generation = _runtimeCoordinator.BeginRefresh();
        _runtimeRefreshCts?.Cancel();
        _runtimeRefreshCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        _runtimeRefreshCts = cts;
        _runtimeRefreshInFlight = true;
        try
        {
            var traceId = TraceIdGenerator.NewTraceId();
            var snapshotTask = _client.GetSnapshotAsync(traceId, cts.Token);
            var healthTask = _client.HealthProbeAsync(cts.Token);
            await Task.WhenAll(snapshotTask, healthTask);
            var projection = AppRuntimeProjector.Project(
                await snapshotTask,
                await healthTask,
                DateTimeOffset.UtcNow,
                RuntimeStaleAfter,
                _lastExecutionPids,
                _lastKnownPids);
            if (cts.IsCancellationRequested
                || !_runtimeCoordinator.TryCommit(generation, projection, out var committed)
                || committed is null)
            {
                return;
            }

            ApplyRuntimeProjection(committed);
            if (announce)
            {
                AppendStatus("Application catalog refreshed from broker state: " + RuntimeSummary(committed) + ".");
            }
        }
        catch (OperationCanceledException)
        {
            // A newer refresh or shutdown superseded this observation; never apply it.
        }
        catch (Exception exception)
        {
            if (cts.IsCancellationRequested || !_runtimeCoordinator.IsCurrent(generation))
            {
                return;
            }

            var stale = _runtimeProjection.AsStale(DateTimeOffset.UtcNow, "broker state unavailable: " + exception.Message);
            if (!_runtimeCoordinator.TryCommit(generation, stale, out var committed) || committed is null)
            {
                return;
            }

            ApplyRuntimeProjection(committed);
            if (announce)
            {
                AppendStatus("Could not refresh applications: " + exception.Message + " Showing stale state, not healthy/stopped claims.");
            }

            // Attempt one bounded registration refresh on a later poll. The displayed state stays
            // STALE until an authoritative observation succeeds.
            _ = TryReconnectAsync();
        }
        finally
        {
            if (ReferenceEquals(_runtimeRefreshCts, cts))
            {
                _runtimeRefreshInFlight = false;
                _runtimeRefreshCts = null;
            }

            cts.Dispose();
        }
    }

    private void ApplyRuntimeProjection(RuntimeProjection projection)
    {
        var useDefaultSelection = !_catalogInitialized;
        _catalogInitialized = true;
        var defaultSelection = new HashSet<string>(StringComparer.Ordinal)
        {
            "sample.watchlist", "sample.risk", DeterministicCommandPlanner.DefaultChartAppId,
        };

        // Update rows in place instead of clearing/re-adding them every poll. Stable row objects
        // keep DataGrid checkbox bindings/cell focus intact (a user's in-progress selection edit
        // must never be overwritten by a refresh) and preserve selection including empty.
        var existing = _apps.ToDictionary(app => app.AppId, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var view in projection.Apps.Where(app => app.Launchable).OrderBy(app => app.DisplayName, StringComparer.Ordinal))
        {
            seen.Add(view.AppId);
            if (existing.TryGetValue(view.AppId, out var row))
            {
                row.Update(view);
                continue;
            }

            var isSelected = useDefaultSelection && defaultSelection.Contains(view.AppId);
            var newRow = new AppRow(view, RuntimeTypeFor(view.AppId), isSelected);
            var insertAt = 0;
            while (insertAt < _apps.Count
                   && string.Compare(_apps[insertAt].DisplayName, newRow.DisplayName, StringComparison.Ordinal) < 0)
            {
                insertAt++;
            }

            _apps.Insert(insertAt, newRow);
        }

        for (var index = _apps.Count - 1; index >= 0; index--)
        {
            if (!seen.Contains(_apps[index].AppId))
            {
                _apps.RemoveAt(index);
            }
        }

        foreach (var view in projection.Apps)
        {
            if (view.CurrentPid > 0)
            {
                _lastKnownPids[view.AppId] = view.CurrentPid;
            }
        }

        _runtimeProjection = projection;
        var age = DateTimeOffset.UtcNow - projection.ObservedAtUtc;
        AppsObservationText.Text = projection.IsStale
            ? FormattableString.Invariant($"Broker state STALE ({age.TotalSeconds:0.0}s old) — {projection.Error}")
            : FormattableString.Invariant($"Broker state observed {age.TotalSeconds:0.0}s ago — {RuntimeSummary(projection)}");
        RenderProcessDetails(_lastResult);
    }

    private static string RuntimeSummary(RuntimeProjection projection)
    {
        var healthy = projection.Apps.Count(app => app.State == RuntimeDisplayState.Healthy);
        var starting = projection.Apps.Count(app => app.State == RuntimeDisplayState.Starting);
        var unhealthy = projection.Apps.Count(app =>
            app.State is RuntimeDisplayState.Unresponsive or RuntimeDisplayState.Unknown or RuntimeDisplayState.Stale);
        return FormattableString.Invariant($"healthy {healthy}/{projection.Apps.Count}, starting {starting}, unknown/unresponsive/stale {unhealthy}");
    }

    private List<WorkflowStageEvent> StageSnapshot()
    {
        lock (_stageEventsGate)
        {
            return _stageEvents.OrderBy(item => item.Sequence).ToList();
        }
    }

    private void RenderTimeline(bool completed)
    {
        var events = StageSnapshot();
        TimelineBox.Text = events.Count == 0
            ? (completed ? "No stage events recorded." : "Waiting for stage events…")
            : StageTimelineFormatter.Format(events);
        if (events.Count == 0)
        {
            TimelineLabel.Text = completed
                ? "Recorded run sequence (read-only; timestamps are actual stage boundaries)."
                : "Live stage events (read-only; timestamps are actual boundaries).";
            return;
        }

        TimelineLabel.Text = completed
            ? "Recorded run sequence (read-only; timestamps are actual stage boundaries)."
            : "Live stage events (read-only; timestamps are actual boundaries).";
    }

    private string TerminalPhase(WorkflowResult result)
    {
        var terminal = StageSnapshot().LastOrDefault(item => item.Stage == WorkflowStage.Completed);
        if (terminal is not null)
        {
            return terminal.Outcome switch
            {
                WorkflowStageOutcome.Succeeded => "COMPLETED",
                WorkflowStageOutcome.Cancelled => "CANCELLED",
                WorkflowStageOutcome.Failed => "FAILED",
                WorkflowStageOutcome.Denied => "DENIED",
                _ => "COMPLETED",
            };
        }

        return result.Success ? "COMPLETED" : "DENIED";
    }

    private void CaptureWorkflowProcessIds(WorkflowResult result)
    {
        _lastExecutionPids.Clear();
        if (result.Plan is null || result.Execution?.Steps is null)
        {
            return;
        }

        for (var index = 0; index < Math.Min(result.Plan.Steps.Count, result.Execution.Steps.Count); index++)
        {
            var step = result.Plan.Steps[index];
            var artifacts = result.Execution.Steps[index].Artifacts;
            if (!string.Equals(step.Action, ActionKinds.LaunchApp, StringComparison.Ordinal)
                || step.AppId is null
                || artifacts is null
                || !artifacts.TryGetValue("processId", out var processText)
                || !int.TryParse(processText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var processId))
            {
                continue;
            }

            _lastExecutionPids[step.AppId] = processId;
        }
    }

    private void RenderProcessDetails(WorkflowResult? result = null)
    {
        var evidence = result is null
            ? null
            : new ProcessRunEvidence(
                result.TraceId,
                result.PlanId,
                result.PlannerProvider,
                result.UsedModel,
                result.UsedModel ? _runProviderModelLabel ?? PlannerModelLabel() : "none",
                result.Success,
                result.DenialCode,
                new Dictionary<string, int>(_lastExecutionPids, StringComparer.Ordinal));
        ProcessesBox.Text = ProcessesFormatter.Format(
            _runtimeProjection,
            _endpoint?.Transport ?? "not connected",
            SelectionModeCombo.SelectedIndex == 1 ? "Strict" : "Preferred",
            evidence,
            _runConfigurationHint);
    }

    private void RenderPlanPreview(WorkflowResult result)
    {
        if (result.Plan is null)
        {
            PlanPreviewLabel.Text = result.Success ? "No plan preview." : "Plan unavailable: " + (result.DenialCode ?? "denied");
            PlanPreviewBox.Text = string.Empty;
            return;
        }

        var actualModel = PlannerStatus.ActualProviderModel(result.UsedModel, _runProviderModelLabel);
        var fallback = !result.UsedModel && result.PlanningNotes.Count > 0;
        var validation = LatestStageOutcome(WorkflowStage.Validating);
        var authorization = LatestStageOutcome(WorkflowStage.Authorizing);
        var lines = new List<string>
        {
            $"plan={result.Plan.PlanId} schema={result.Plan.SchemaVersion}",
            $"planner={result.PlannerProvider} usedModel={(result.UsedModel ? "true" : "false")} providerModel={actualModel}" +
                (fallback ? " fallback=deterministic" : ""),
            "validation=" + (validation is null
                ? "not-observed"
                : validation == WorkflowStageOutcome.Succeeded
                    ? "PASS"
                    : "DENIED " + (LatestStageReason(WorkflowStage.Validating) ?? "")),
            "authorization=" + (authorization is null
                ? "not-observed"
                : authorization == WorkflowStageOutcome.Succeeded
                    ? "PASS"
                    : "DENIED " + (LatestStageReason(WorkflowStage.Authorizing) ?? "")),
            "execution=" + (result.Success ? "success" : "denied/failed " + (result.DenialCode ?? "")),
        };
        lines.AddRange(result.Plan.Steps.Select((step, index) =>
            $"{index + 1}. {step.Action}" +
            (step.AppId is null ? "" : $" app={step.AppId}") +
            (step.ContextRef is null ? "" : $" context={step.ContextRef}") +
            (step.Layout is null ? "" : $" layout={step.Layout}") +
            (step.Mode is null ? "" : $" mode={step.Mode}")));
        PlanPreviewBox.Text = string.Join(Environment.NewLine, lines);
        var currentKey = ConfigurationKey(CurrentPlannerConfiguration());
        var historical = !string.Equals(currentKey, _lastRunConfigurationKey, StringComparison.Ordinal);
        PlanPreviewLabel.Text = historical
            ? "Last run plan preview (historical; configuration changed):"
            : result.Success && validation == WorkflowStageOutcome.Succeeded && authorization == WorkflowStageOutcome.Succeeded
                ? "Validated and authorized plan preview (read-only; recorded run):"
                : "Last run plan (not successful/authorized; read-only):";
    }

    private WorkflowStageOutcome? LatestStageOutcome(WorkflowStage stage) =>
        StageSnapshot()
            .Where(item => item.Stage == stage && item.Outcome != WorkflowStageOutcome.Started)
            .Select(item => (WorkflowStageOutcome?)item.Outcome)
            .LastOrDefault();

    private string? LatestStageReason(WorkflowStage stage) =>
        StageSnapshot()
            .Where(item => item.Stage == stage && item.Outcome != WorkflowStageOutcome.Started && !string.IsNullOrWhiteSpace(item.ReasonCode))
            .Select(item => item.ReasonCode)
            .LastOrDefault();

    private static string RuntimeTypeFor(string appId) => appId.Contains("webview2", StringComparison.OrdinalIgnoreCase)
        ? "WebView2"
        : appId.StartsWith("sample.", StringComparison.Ordinal) ? "WPF" : "desktop";

    private void LoadInstructionTemplates()
    {
        var result = _instructionStore.Load();
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            AppendStatus("Instruction library: " + result.Error + (result.QuarantinedPath is null ? "" : " Quarantined: " + result.QuarantinedPath));
        }

        _templates = result.Templates.ToList();
        _suppressTemplateSelection = true;
        SavedInstructionsCombo.ItemsSource = _templates;
        SavedInstructionsCombo.SelectedIndex = -1;
        _suppressTemplateSelection = false;
        _activeTemplateId = null;
    }

    private void LoadTemplateIntoEditor(InstructionTemplate template)
    {
        _activeTemplateId = template.Id;
        InstructionTitleBox.Text = template.Title;
        CommandBox.Text = template.Instruction;
        PhaseText.Text = "IDLE";
        // Template loading changes only instruction text; it never enables consent or changes
        // classification. Refresh the requested-configuration hint after the load.
        UpdateConfigurationHint();
    }

    private void PopulateTemplateCombo(string? selectId)
    {
        _suppressTemplateSelection = true;
        SavedInstructionsCombo.ItemsSource = null;
        SavedInstructionsCombo.ItemsSource = _templates;
        SavedInstructionsCombo.SelectedItem = selectId is null
            ? null
            : _templates.FirstOrDefault(template => template.Id == selectId);
        _suppressTemplateSelection = false;
    }

    private void OnSavedInstructionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_suppressTemplateSelection || SavedInstructionsCombo.SelectedItem is not InstructionTemplate template)
        {
            return;
        }

        LoadTemplateIntoEditor(template);
    }

    private void OnNewInstructionClick(object sender, RoutedEventArgs e)
    {
        _activeTemplateId = null;
        InstructionTitleBox.Text = string.Empty;
        CommandBox.Text = string.Empty;
        PopulateTemplateCombo(null);
        PhaseText.Text = "IDLE";
        InstructionTitleBox.Focus();
    }

    private void OnSaveInstructionClick(object sender, RoutedEventArgs e)
    {
        var title = InstructionTitleBox.Text;
        var instruction = CommandBox.Text;
        if (!InstructionTemplateStore.TryValidate(title, instruction, out var error))
        {
            AppendStatus("Instruction not saved: " + error);
            return;
        }

        var existing = _activeTemplateId is null
            ? null
            : _templates.FirstOrDefault(template => template.Id == _activeTemplateId);
        var duplicateTitle = _templates.Any(template =>
            template.Id != existing?.Id
            && string.Equals(template.Title, title.Trim(), StringComparison.OrdinalIgnoreCase));
        if (duplicateTitle)
        {
            AppendStatus("Instruction not saved: a template with that title already exists.");
            return;
        }

        InstructionTemplate saved;
        if (existing is null)
        {
            saved = InstructionTemplateStore.NewTemplate(title, instruction);
            _templates.Add(saved);
        }
        else
        {
            saved = InstructionTemplateStore.WithUpdatedText(existing, title, instruction);
            var index = _templates.FindIndex(template => template.Id == existing.Id);
            _templates[index] = saved;
        }

        var saveResult = _instructionStore.Save(_templates);
        if (!saveResult.Success)
        {
            AppendStatus("Instruction not saved: " + saveResult.Error);
            return;
        }

        _activeTemplateId = saved.Id;
        PopulateTemplateCombo(saved.Id);
        AppendStatus($"Saved local instruction template '{saved.Title}' (user-scoped, not Git-tracked).");
    }

    private void OnDuplicateInstructionClick(object sender, RoutedEventArgs e)
    {
        var source = _templates.FirstOrDefault(template => template.Id == _activeTemplateId);
        if (source is null)
        {
            AppendStatus("Select a saved instruction to duplicate.");
            return;
        }

        var duplicate = InstructionTemplateStore.Duplicate(source);
        var uniqueTitle = duplicate.Title;
        var suffix = 2;
        while (_templates.Any(template => string.Equals(template.Title, uniqueTitle, StringComparison.OrdinalIgnoreCase)))
        {
            uniqueTitle = duplicate.Title + " " + suffix++;
        }

        duplicate = duplicate with { Title = uniqueTitle };
        _templates.Add(duplicate);
        var saveResult = _instructionStore.Save(_templates);
        if (!saveResult.Success)
        {
            _templates.Remove(duplicate);
            AppendStatus("Duplicate not saved: " + saveResult.Error);
            return;
        }

        _activeTemplateId = duplicate.Id;
        PopulateTemplateCombo(duplicate.Id);
        LoadTemplateIntoEditor(duplicate);
        AppendStatus($"Duplicated instruction as '{duplicate.Title}'.");
    }

    private void OnDeleteInstructionClick(object sender, RoutedEventArgs e)
    {
        var target = _templates.FirstOrDefault(template => template.Id == _activeTemplateId);
        if (target is null)
        {
            AppendStatus("Select a saved instruction to delete.");
            return;
        }

        if (MessageBox.Show($"Delete local template '{target.Title}'?", "AetherWorkspace",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _templates.Remove(target);
        var saveResult = _instructionStore.Save(_templates);
        if (!saveResult.Success)
        {
            AppendStatus("Delete failed: " + saveResult.Error);
            return;
        }

        _activeTemplateId = null;
        PopulateTemplateCombo(null);
        InstructionTitleBox.Text = string.Empty;
        CommandBox.Text = string.Empty;
        AppendStatus($"Deleted local template '{target.Title}'.");
    }

    private async void OnRefreshAppsClick(object sender, RoutedEventArgs e) => await RefreshApplicationsAsync(announce: true);

    private async void OnLaunchSelectedClick(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            AppendStatus("Broker is not connected.");
            return;
        }

        var selected = _apps.Where(app => app.IsSelected && app.Launchable).ToArray();
        if (selected.Length == 0)
        {
            AppendStatus("Select at least one application first.");
            return;
        }

        var launched = 0;
        foreach (var app in selected)
        {
            try
            {
                var reply = await _client.LaunchAppAsync(app.AppId, TraceIdGenerator.NewTraceId());
                if (reply.Accepted)
                {
                    launched++;
                }
                else
                {
                    AppendStatus($"Launch {app.AppId} denied: {reply.DenialCode} {reply.DenialMessage}");
                }
            }
            catch (Exception exception)
            {
                AppendStatus($"Launch {app.AppId} failed: " + exception.Message);
            }
        }

        AppendStatus($"Launch Selected: {launched}/{selected.Length} accepted by the broker (not an AI workflow run).");
        await RefreshApplicationsAsync();
    }

    private AppRow? RowFromButton(object sender) => (sender as System.Windows.Controls.Button)?.Tag as AppRow;

    private async void OnLaunchAppClick(object sender, RoutedEventArgs e)
    {
        if (_client is null || RowFromButton(sender) is not { } app)
        {
            return;
        }

        try
        {
            var reply = await _client.LaunchAppAsync(app.AppId, TraceIdGenerator.NewTraceId());
            if (reply.Accepted)
            {
                AppendStatus($"Launch {app.AppId} accepted (PID {reply.ProcessId}); waiting for authoritative registration/health.");
            }
            else
            {
                AppendStatus($"Launch denied: {reply.DenialCode} {reply.DenialMessage}");
            }

            await RefreshApplicationsAsync();
        }
        catch (Exception exception)
        {
            AppendStatus("Launch failed: " + exception.Message);
        }
    }

    private void OnFocusAppClick(object sender, RoutedEventArgs e)
    {
        if (RowFromButton(sender) is not { } app)
        {
            return;
        }

        var runtime = _runtimeProjection.Find(app.AppId);
        var processId = runtime?.CurrentPid ?? 0;
        if (processId <= 0)
        {
            AppendStatus($"Focus {app.AppId}: no current live PID in broker state (status {runtime?.StatusText ?? "UNKNOWN"}).");
            return;
        }

        try
        {
            var process = Process.GetProcessById(processId);
            if (process.MainWindowHandle == IntPtr.Zero)
            {
                AppendStatus($"Focus {app.AppId}: process {processId} has no top-level window yet.");
                return;
            }

            ShowWindow(process.MainWindowHandle, 9);
            SetForegroundWindow(process.MainWindowHandle);
            AppendStatus($"Focused {app.AppId} (PID {processId}).");
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            AppendStatus($"Focus {app.AppId} failed: " + exception.Message);
        }
    }

    private async void OnStopAppClick(object sender, RoutedEventArgs e)
    {
        if (_client is null || RowFromButton(sender) is not { } app)
        {
            return;
        }

        try
        {
            var reply = await _client.StopAppAsync(app.AppId, instanceId: null, TraceIdGenerator.NewTraceId());
            AppendStatus(reply.Stopped
                ? $"Stop {app.AppId}: accepted."
                : $"Stop {app.AppId} denied: {reply.DenialCode} {reply.DenialMessage}");
            await RefreshApplicationsAsync();
        }
        catch (Exception exception)
        {
            AppendStatus("Stop failed: " + exception.Message);
        }
    }

    private async void OnRestartAppClick(object sender, RoutedEventArgs e)
    {
        if (_client is null || RowFromButton(sender) is not { } app)
        {
            return;
        }

        try
        {
            var reply = await _client.RestartAppAsync(app.AppId, TraceIdGenerator.NewTraceId());
            AppendStatus(reply.Accepted
                ? $"Restart {app.AppId}: accepted (instance {reply.InstanceId}); health will refresh."
                : $"Restart {app.AppId} denied: {reply.DenialCode} {reply.DenialMessage}");
            await RefreshApplicationsAsync();
        }
        catch (Exception exception)
        {
            AppendStatus("Restart failed: " + exception.Message);
        }
    }

    private void OnDemoPresetClick(object sender, RoutedEventArgs e)
    {
        foreach (var app in _apps)
        {
            app.IsSelected = app.AppId is "sample.watchlist" or "sample.risk" or DeterministicCommandPlanner.WebView2ChartAppId;
        }

        SelectionModeCombo.SelectedIndex = 1; // Strict
        PlannerCombo.SelectedIndex = 0;       // deterministic reference demo
        _activeTemplateId = null;
        PopulateTemplateCombo(null);
        InstructionTitleBox.Text = "WebView2 workspace demo";
        CommandBox.Text =
            "Open Northstar bond analytics, show the associated risk view, synchronize this instrument across the workspace and summarize the exposure privately.";
        PhaseText.Text = "PRESET";
        AppendStatus("WebView2 demo preset: watchlist + risk + WebView2 chart selected, Strict mode, deterministic planner. Click Run Instruction.");
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private async void OnExportDiagnostics(object sender, RoutedEventArgs e)
    {
        if (_lastResult is null)
        {
            DiagnosticsStatusText.Text = "Run a workflow first.";
            return;
        }

        try
        {
            var result = _lastResult;
            var timeline = (result.Execution?.Steps ?? [])
                .Select((step, index) => new DiagnosticsTimelineEntry(index + 1, step.Action, step.State.ToString().ToLowerInvariant(), step.Code, null))
                .ToArray();
            IReadOnlyList<DiagnosticsApp> apps = [];
            if (_client is not null)
            {
                var snapshot = await _client.GetSnapshotAsync(result.TraceId);
                var health = await _client.HealthProbeAsync();
                apps = snapshot.Apps
                    .Select(app => new DiagnosticsApp(
                        app.AppId,
                        health.AppHealth.FirstOrDefault(entry => entry.StartsWith(app.AppId + "=", StringComparison.Ordinal)) ?? "UNKNOWN",
                        0))
                    .ToArray();
            }

            var entries = _auditSink.Snapshot();
            var verification = _auditSink.Verify();
            var counts = entries
                .GroupBy(entry => entry.EventType, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            var cloud = CloudConsentCheck.IsChecked == true;
            var bundle = DiagnosticsBundleBuilder.Build(
                new DiagnosticsRun(
                    result.Success ? "succeeded" : "denied",
                    result.TraceId,
                    result.PlanId,
                    result.Classification.ToWireName(),
                    result.DenialCode,
                    result.DurationMs,
                    result.PlannerProvider,
                    result.UsedModel),
                timeline,
                apps,
                new DiagnosticsAudit(verification.EntryCount, verification.Valid, 0, true, counts),
                new DiagnosticsProviders(cloud ? "cloud-consent" : "local-private", "DeterministicLocal", null, null, null, cloud, cloud, false, false),
                offline: true,
                generatedAtUtc: DateTimeOffset.UtcNow);
            var path = DiagnosticsBundleBuilder.WriteFile(
                bundle,
                Path.Combine(Path.GetTempPath(), "aether-diagnostics-" + result.TraceId + ".json"));
            DiagnosticsStatusText.Text = "Saved: " + path;
            AppendStatus("Sanitized diagnostics exported to " + path + " (no telemetry upload).");
        }
        catch (Exception exception)
        {
            DiagnosticsStatusText.Text = "Export failed: " + exception.Message;
            AppendStatus("Diagnostics export failed: " + exception.Message);
        }
    }

    private async void OnDemoLayoutClick(object sender, RoutedEventArgs e)
    {
        if (_client is null)
        {
            AppendStatus("Broker is not connected; demo layout cannot be arranged.");
            return;
        }

        try
        {
            var area = SystemParameters.WorkArea;
            this.WindowState = System.Windows.WindowState.Normal;
            Left = area.Left;
            Top = area.Top;
            Width = Math.Max(720, area.Width);
            Height = 220;

            var reply = await _client.ArrangeWindowsAsync(Layouts.DemoGrid, TraceIdGenerator.NewTraceId());
            AppendStatus(reply.Applied
                ? $"Demo layout: {reply.Layout?.Placements.Count ?? 0} windows arranged below the command surface."
                : $"Demo layout denied: {reply.DenialCode} {reply.DenialMessage}");
        }
        catch (Exception exception)
        {
            AppendStatus("Demo layout failed: " + exception.Message);
        }
    }

    private void RenderTelemetry(UiTelemetrySnapshot? telemetry)
    {
        if (telemetry is null)
        {
            UiTelemetryText.Text = "ui telemetry: no frames captured";
            return;
        }

        if (telemetry.FrameCount == 0)
        {
            UiTelemetryText.Text = FormattableString.Invariant(
                $"ui telemetry: no frames captured command={telemetry.CommandDurationMs}ms ws={telemetry.WorkingSetMb:0.#}MB gc={telemetry.ManagedMemoryMb:0.#}MB");
            return;
        }

        // Machine-readable evidence must stay locale-independent (Russian Windows uses comma decimals).
        UiTelemetryText.Text = FormattableString.Invariant($"ui frames={telemetry.FrameCount} p50={telemetry.P50FrameMs:0.##}ms p95={telemetry.P95FrameMs:0.##}ms p99={telemetry.P99FrameMs:0.##}ms max={telemetry.MaxFrameMs:0.##}ms long={telemetry.LongFrames} command={telemetry.CommandDurationMs}ms ws={telemetry.WorkingSetMb:0.#}MB gc={telemetry.ManagedMemoryMb:0.#}MB");
    }

    private static void WriteTelemetryIfConfigured(WorkflowResult result, UiTelemetrySnapshot telemetry)
    {
        var path = Environment.GetEnvironmentVariable("AETHER_UI_TELEMETRY_FILE");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var line = JsonSerializer.Serialize(new
            {
                timestampUtc = DateTimeOffset.UtcNow,
                traceId = result.TraceId,
                success = result.Success,
                planner = result.PlannerProvider,
                usedModel = result.UsedModel,
                commandDurationMs = telemetry.CommandDurationMs,
                frameCount = telemetry.FrameCount,
                p50FrameMs = telemetry.P50FrameMs,
                p95FrameMs = telemetry.P95FrameMs,
                p99FrameMs = telemetry.P99FrameMs,
                maxFrameMs = telemetry.MaxFrameMs,
                longFrames = telemetry.LongFrames,
                workingSetMb = telemetry.WorkingSetMb,
                managedMemoryMb = telemetry.ManagedMemoryMb,
            });
            File.AppendAllText(path, line + Environment.NewLine);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _runCancellation?.Cancel();
        AppendStatus("Cancellation requested; the executor will stop at the next step boundary.");
    }

    private void RenderResult(WorkflowResult result)
    {
        _lastResult = result;
        _inspector.Clear();
        var sequence = 1;
        _inspector.Add(new InspectorRow(sequence++, "Broker IPC", "connected", _endpoint?.Transport ?? "local"));
        var validationOutcome = LatestStageOutcome(WorkflowStage.Validating);
        var authorizationOutcome = LatestStageOutcome(WorkflowStage.Authorizing);
        _inspector.Add(new InspectorRow(
            sequence++,
            "Plan validated",
            validationOutcome switch
            {
                WorkflowStageOutcome.Succeeded => "succeeded",
                WorkflowStageOutcome.Denied => "denied",
                WorkflowStageOutcome.Failed => "failed",
                null => "not-observed",
                _ => validationOutcome.Value.ToString().ToLowerInvariant(),
            },
            LatestStageReason(WorkflowStage.Validating) ?? ""));
        _inspector.Add(new InspectorRow(
            sequence++,
            "Plan authorized",
            authorizationOutcome switch
            {
                WorkflowStageOutcome.Succeeded => "succeeded",
                WorkflowStageOutcome.Denied => "denied",
                WorkflowStageOutcome.Failed => "failed",
                null => "not-observed",
                _ => authorizationOutcome.Value.ToString().ToLowerInvariant(),
            },
            LatestStageReason(WorkflowStage.Authorizing) ?? ""));
        foreach (var step in result.Execution?.Steps ?? [])
        {
            _inspector.Add(new InspectorRow(
                sequence++,
                ReadableAction(step.Action),
                step.State.ToString().ToLowerInvariant(),
                step.Code ?? ""));
        }

        if (!string.IsNullOrWhiteSpace(result.DenialCode))
        {
            _inspector.Add(new InspectorRow(sequence, "Policy denied", "denied", result.DenialCode));
        }

        foreach (var step in result.Execution?.Steps ?? [])
        {
            _steps.Add(new StepRow(
                step.Index + 1,
                $"{step.Action}",
                step.State.ToString(),
                step.Code ?? ""));
        }

        if (result.Summary is not null)
        {
            SummaryBox.Text = result.Summary.Text;
        }

        var verification = _auditSink.Verify();
        if (_lastTelemetry is not null)
        {
            RenderTelemetry(_lastTelemetry);
        }

        var egressEvents = _auditSink.Snapshot()
            .Where(entry => string.Equals(entry.EventType, AuditEventTypes.Egress, StringComparison.Ordinal))
            .ToArray();
        var egressSucceeded = egressEvents.Count(entry => string.Equals(entry.Outcome, AuditOutcomes.Succeeded, StringComparison.Ordinal));
        var egressDenied = egressEvents.Count(entry => string.Equals(entry.Outcome, AuditOutcomes.Denied, StringComparison.Ordinal));
        var actualModel = PlannerStatus.ActualProviderModel(result.UsedModel, _runProviderModelLabel);
        TraceBox.Text =
            $"trace: {result.TraceId}{Environment.NewLine}" +
            $"plan: {result.PlanId ?? "n/a"} ({result.PlannerProvider}, usedModel={(result.UsedModel ? "true" : "false")}, providerModel={actualModel}){Environment.NewLine}" +
            $"requested: {_runConfigurationHint ?? "not recorded"}{Environment.NewLine}" +
            $"classification: {result.Classification.ToWireName()} ({string.Join(", ", result.ClassificationReasons)}){Environment.NewLine}" +
            $"duration: {result.DurationMs} ms{Environment.NewLine}" +
            $"egress: attempts={egressEvents.Length} succeeded={egressSucceeded} denied={egressDenied}{Environment.NewLine}" +
            $"audit: {verification.EntryCount} entries, chain valid={verification.Valid}{Environment.NewLine}" +
            (result.Summary is null
                ? ""
                : $"summary provider: {result.Summary.Provider}, output classification: {result.Summary.OutputClassification.ToWireName()}{Environment.NewLine}") +
            (result.DenialCode is null
                ? ""
                : $"denial: {result.DenialCode} ({result.DenialCategory}){Environment.NewLine}") +
            (result.PlanningNotes.Count == 0
                ? ""
                : "planning notes: " + string.Join("; ", result.PlanningNotes) + Environment.NewLine) +
            (_lastTelemetry is null || _lastTelemetry.FrameCount == 0
                ? ""
                : FormattableString.Invariant($"ui: frames={_lastTelemetry.FrameCount} p50={_lastTelemetry.P50FrameMs:0.##}ms p95={_lastTelemetry.P95FrameMs:0.##}ms p99={_lastTelemetry.P99FrameMs:0.##}ms max={_lastTelemetry.MaxFrameMs:0.##}ms long={_lastTelemetry.LongFrames} command={_lastTelemetry.CommandDurationMs}ms{Environment.NewLine}"));

        if (result.Success)
        {
            AppendStatus("Workflow succeeded. Trace " + result.TraceId);
        }
        else
        {
            var terminal = StageSnapshot().LastOrDefault(item => item.Stage == WorkflowStage.Completed);
            var label = terminal?.Outcome switch
            {
                WorkflowStageOutcome.Failed => "failed",
                WorkflowStageOutcome.Cancelled => "cancelled",
                _ => "denied",
            };
            AppendStatus($"Workflow {label}: {result.DenialCode} ({result.DenialCategory}). {result.DenialMessage}");
        }
    }

    private void SetRunningState(bool running)
    {
        _running = running;
        RunButton.IsEnabled = !running;
        CancelButton.IsEnabled = running;
        CommandBox.IsEnabled = !running;
        ClassificationCombo.IsEnabled = !running;
        CloudConsentCheck.IsEnabled = !running;
        PlannerCombo.IsEnabled = !running;
        SelectionModeCombo.IsEnabled = !running;
        NewInstructionButton.IsEnabled = !running;
        SaveInstructionButton.IsEnabled = !running;
        DuplicateInstructionButton.IsEnabled = !running;
        DeleteInstructionButton.IsEnabled = !running;
        SavedInstructionsCombo.IsEnabled = !running;
        InstructionTitleBox.IsEnabled = !running;
        AppsGrid.IsEnabled = !running;
        DemoPresetButton.IsEnabled = !running;
        DemoLayoutButton.IsEnabled = !running;
    }

    private PlannerConfiguration CurrentPlannerConfiguration()
    {
        var settings = ModelProviderCatalog.FromEnvironment().Planner;
        return new PlannerConfiguration(
            PlannerCombo.SelectedIndex == 1,
            SelectedClassification(),
            CloudConsentCheck.IsChecked == true,
            settings.ProviderId,
            settings.Model,
            settings.IsCloud,
            settings.IsConfigured,
            settings.IsValid,
            settings.ConfigurationError);
    }

    private static string ConfigurationKey(PlannerConfiguration configuration) =>
        string.Join('|',
            configuration.LlmAssisted,
            configuration.Classification,
            configuration.ExternalConsent,
            configuration.ProviderId,
            configuration.Model,
            configuration.IsCloud,
            configuration.Configured,
            configuration.Valid);

    private void UpdateConfigurationHint()
    {
        if (ConfigurationHintText is null || PlannerCombo is null)
        {
            return;
        }

        var configuration = CurrentPlannerConfiguration();
        ConfigurationHintText.Text = PlannerStatus.DescribeConfiguration(configuration);
        if (_lastResult is not null
            && _lastRunConfigurationKey is not null
            && !string.Equals(ConfigurationKey(configuration), _lastRunConfigurationKey, StringComparison.Ordinal))
        {
            PlanPreviewLabel.Text = "Last run plan preview (historical; configuration changed):";
        }
    }

    private void OnConfigurationSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        UpdateConfigurationHint();

    private void OnConfigurationChanged(object sender, RoutedEventArgs e) => UpdateConfigurationHint();

    private string PlannerModelLabel()
    {
        if (PlannerCombo.SelectedIndex == 0)
        {
            return "deterministic-grammar";
        }

        var settings = ModelProviderCatalog.FromEnvironment().Planner;
        return settings.IsValid
            ? $"{settings.ProviderId}/{settings.Model}"
            : $"{settings.ProviderId} (unconfigured)";
    }

    private string SelectedClassification() =>
        (ClassificationCombo.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "UNKNOWN";

    private void AppendStatus(string message) =>
        StatusBox.AppendText($"[{DateTimeOffset.Now:HH:mm:ss}] {message}{Environment.NewLine}");

    private static BrokerEndpointInfo LoadEndpoint()
    {
        var configured = Environment.GetEnvironmentVariable("AETHER_ENDPOINT_FILE");
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(configured))
        {
            candidates.Add(configured);
        }

        candidates.Add(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AetherWorkspace",
            "broker-endpoint.json"));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, ".aether", "demo", "broker-endpoint.json"));

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return BrokerEndpointInfo.Read(candidate);
            }
        }

        throw new FileNotFoundException("Broker handshake file not found. Start the broker with --endpoint-file and set AETHER_ENDPOINT_FILE.");
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _runtimeTimer.Stop();
        _lifetimeCts.Cancel();
        _runtimeRefreshCts?.Cancel();
        _runtimeCoordinator.Invalidate();
        _runCancellation?.Cancel();
        _client?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _lifetimeCts.Dispose();
    }

    private async void OnRuntimeTimerTick(object? sender, EventArgs e)
    {
        if (_runtimeRefreshInFlight || _client is null || _running)
        {
            return;
        }

        await RefreshApplicationsAsync();
    }

    private sealed record StepRow(int Index, string Action, string State, string Code);

    private static string ReadableAction(string action) => action switch
    {
        "LaunchApp" => "Apps registered",
        "PublishContext" => "Context published",
        "ArrangeWindows" => "Layout completed",
        "SummarizeContext" => "Summary produced",
        "ValidatePlan" => "Plan validated",
        _ => action,
    };
}

public sealed record InspectorRow(int Sequence, string Action, string State, string Code);

/// <summary>One selectable app row in the AI Command Center; updated in place from the same authoritative projection as Processes.</summary>
public sealed class AppRow : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _displayName;
    private string _status;
    private string _pidText;
    private int _currentPid;
    private string _instanceId;
    private string _reason;
    private bool _isStale;

    public AppRow(AppRuntimeView view, string runtimeType, bool isSelected)
    {
        ArgumentNullException.ThrowIfNull(view);
        AppId = view.AppId;
        RuntimeType = runtimeType;
        Launchable = view.Launchable;
        _displayName = view.DisplayName;
        _status = view.StatusText;
        _pidText = view.PidText;
        _currentPid = view.CurrentPid;
        _instanceId = view.InstanceId ?? "";
        _reason = view.Reason ?? "";
        _isStale = view.IsStale;
        _isSelected = isSelected;
    }

    public string AppId { get; }

    public string RuntimeType { get; }

    public bool Launchable { get; }

    public string DisplayName
    {
        get => _displayName;
        private set => SetField(ref _displayName, value, nameof(DisplayName));
    }

    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value, nameof(Status));
    }

    public string PidText
    {
        get => _pidText;
        private set => SetField(ref _pidText, value, nameof(PidText));
    }

    public int CurrentPid
    {
        get => _currentPid;
        private set => SetField(ref _currentPid, value, nameof(CurrentPid));
    }

    public string InstanceId
    {
        get => _instanceId;
        private set => SetField(ref _instanceId, value, nameof(InstanceId));
    }

    public string Reason
    {
        get => _reason;
        private set => SetField(ref _reason, value, nameof(Reason));
    }

    public bool IsStale
    {
        get => _isStale;
        private set => SetField(ref _isStale, value, nameof(IsStale));
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value, nameof(IsSelected));
    }

    public void Update(AppRuntimeView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        DisplayName = view.DisplayName;
        Status = view.StatusText;
        PidText = view.PidText;
        CurrentPid = view.CurrentPid;
        InstanceId = view.InstanceId ?? "";
        Reason = view.Reason ?? "";
        IsStale = view.IsStale;
    }

    private void SetField<T>(ref T field, T value, string propertyName)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
