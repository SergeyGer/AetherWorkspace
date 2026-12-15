using Aether.Contracts.Models;

namespace Aether.Execution.Executor;

/// <summary>
/// Read-only signal raised at a real executor stage boundary (validation, whole-plan authorization,
/// first execution). It never alters authorization and is safe for UI/evidence observers.
/// </summary>
public sealed record ExecutionStageSignal(
    string? PlanId,
    WorkflowStage Stage,
    WorkflowStageOutcome Outcome,
    string? ReasonCode,
    DateTimeOffset ObservedUtc);

/// <summary>Bounded execution limits. Values can be tightened per deployment.</summary>
public sealed record ExecutionOptions
{
    public int MaxActionsPerPlan { get; init; } = PlanLimits.DefaultMaxActions;

    public TimeSpan StepTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan PlanTimeout { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan CompensationTimeout { get; init; } = TimeSpan.FromSeconds(2);

    public bool ExecuteCompensationsOnFailure { get; init; } = true;

    /// <summary>Optional read-only stage observer; exceptions are swallowed and never affect execution.</summary>
    public Action<ExecutionStageSignal>? StageObserver { get; init; }
}
