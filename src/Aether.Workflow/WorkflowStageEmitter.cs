using Aether.Contracts.Models;

namespace Aether.Workflow;

/// <summary>
/// Monotonic, trace-correlated stage event emitter for one workflow run. Observer exceptions are
/// swallowed so UI/evidence observers can never influence authorization or execution.
/// </summary>
internal sealed class WorkflowStageEmitter
{
    private readonly object _gate = new();
    private readonly Action<WorkflowStageEvent>? _observer;
    private readonly string _runId;
    private readonly string _traceId;
    private readonly string? _configuredModel;
    private readonly TimeProvider _timeProvider;
    private long _sequence;
    private string? _planId;
    private string? _plannerProvider;
    private bool? _usedModel;
    private string? _providerModel;

    public WorkflowStageEmitter(
        Action<WorkflowStageEvent>? observer,
        string runId,
        string traceId,
        string? configuredModel,
        TimeProvider timeProvider)
    {
        _observer = observer;
        _runId = runId;
        _traceId = traceId;
        _configuredModel = string.IsNullOrWhiteSpace(configuredModel) ? null : configuredModel.Trim();
        _timeProvider = timeProvider;
    }

    public void SetPlan(string? planId, string? plannerProvider, bool usedModel, bool fallback)
    {
        lock (_gate)
        {
            _planId = string.IsNullOrWhiteSpace(planId) ? null : planId;
            _plannerProvider = plannerProvider;
            _usedModel = usedModel;
            _providerModel = usedModel && !fallback ? _configuredModel : null;
        }
    }

    public void SetPlanner(string? plannerProvider, bool usedModel)
    {
        lock (_gate)
        {
            _plannerProvider = plannerProvider;
            _usedModel = usedModel;
            _providerModel = usedModel ? _configuredModel : null;
        }
    }

    public void Emit(
        WorkflowStage stage,
        WorkflowStageOutcome outcome,
        string? reasonCode = null,
        string? planId = null,
        DateTimeOffset? observedUtc = null,
        bool? usedModelOverride = null)
    {
        if (_observer is null)
        {
            return;
        }

        WorkflowStageEvent stageEvent;
        lock (_gate)
        {
            _sequence++;
            var usedModel = usedModelOverride ?? _usedModel;
            stageEvent = new WorkflowStageEvent(
                _runId,
                _traceId,
                planId ?? _planId,
                _sequence,
                stage,
                outcome,
                string.IsNullOrWhiteSpace(reasonCode) ? null : reasonCode,
                observedUtc ?? _timeProvider.GetUtcNow(),
                _plannerProvider,
                usedModel,
                usedModel == true ? _providerModel : null);
        }

        try
        {
            _observer(stageEvent);
        }
        catch
        {
            // Progress/timeline UI is read-only and must never influence authorization or execution.
        }
    }
}
