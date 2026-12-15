namespace Aether.Contracts.Models;

/// <summary>Actual ordered workflow phases exposed to the read-only UI/evidence timeline.</summary>
public enum WorkflowStage
{
    Classifying = 0,
    Planning = 1,
    Validating = 2,
    Authorizing = 3,
    Executing = 4,
    Completed = 5,
}

/// <summary>Outcome of an observed stage boundary; terminal states are distinguished.</summary>
public enum WorkflowStageOutcome
{
    Started = 0,
    Succeeded = 1,
    Denied = 2,
    Failed = 3,
    Cancelled = 4,
}

/// <summary>
/// One genuine, trace-correlated stage event. Sequence is monotonic per run; observedUtc is read at
/// the actual boundary. The event carries only redacted provenance (no prompts, secrets or provider
/// payloads). Observer failures must never influence authorization or execution.
/// </summary>
public sealed record WorkflowStageEvent(
    string RunId,
    string TraceId,
    string? PlanId,
    long Sequence,
    WorkflowStage Stage,
    WorkflowStageOutcome Outcome,
    string? ReasonCode,
    DateTimeOffset ObservedUtc,
    string? PlannerProvider,
    bool? UsedModel,
    string? ProviderModel);
