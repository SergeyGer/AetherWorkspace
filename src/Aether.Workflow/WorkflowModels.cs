using Aether.Contracts;
using Aether.Contracts.Errors;
using Aether.Contracts.Models;
using Aether.Execution.Results;
using Aether.Execution.Executor;

namespace Aether.Workflow;

/// <summary>One operator-requested workflow run.</summary>
public sealed record WorkflowRequest(
    string Command,
    DataClassification SourceClassification,
    string? TraceId = null,
    ActionPlan? SuppliedPlan = null,
    string SourceAppId = "aether.shell",
    LaunchSelectionContext? LaunchSelection = null);

/// <summary>Safe summary output returned to the shell (never written to audit).</summary>
public sealed record SummaryOutcome(
    string? Text,
    string Provider,
    DataClassification OutputClassification,
    int RedactionCount);

/// <summary>Structured workflow outcome for the shell, tests and evidence capture.</summary>
public sealed record WorkflowResult(
    bool Success,
    string TraceId,
    string? PlanId,
    ActionPlan? Plan,
    DataClassification Classification,
    IReadOnlyList<string> ClassificationReasons,
    PlanExecutionResult? Execution,
    SummaryOutcome? Summary,
    string? DenialCode,
    string? DenialMessage,
    DenialCategory DenialCategory,
    string PlannerProvider,
    bool UsedModel,
    long DurationMs)
{
    /// <summary>Truthful, redacted planner provenance notes (for example a cloud-plan fallback reason).</summary>
    public IReadOnlyList<string> PlanningNotes { get; init; } = [];

    public static WorkflowResult Denied(
        string traceId,
        DataClassification classification,
        IReadOnlyList<string> reasons,
        string denialCode,
        string denialMessage,
        string plannerProvider,
        bool usedModel,
        long durationMs,
        ActionPlan? plan = null,
        PlanExecutionResult? execution = null) =>
        new(false, traceId, plan?.PlanId, plan, classification, reasons, execution, null, denialCode, denialMessage,
            AetherErrorCodes.GetDenialCategory(denialCode), plannerProvider, usedModel, durationMs);
}

/// <summary>Explicit planning preference for the truthful demo tracks.</summary>
public enum PlanGenerationMode
{
    /// <summary>Offline deterministic grammar first; an optional cloud planner is only a fallback.</summary>
    DeterministicPreferred = 0,

    /// <summary>Explicit LLM-assisted opt-in: try the configured cloud planner first, fall back to
    /// deterministic planning with truthful provider/usedModel labels if it fails.</summary>
    CloudPreferred = 1,
}

public enum WorkflowPhase
{
    Classifying = 0,
    Planning = 1,
    Validating = 2,
    Authorizing = 3,
    Executing = 4,
    Completed = 5,
    Denied = 6,
    Failed = 7,
    Cancelled = 8,
}

public sealed record WorkflowOrchestratorOptions
{
    /// <summary>Optional Shell progress observer; phases are advisory and never affect authorization.</summary>
    public Action<WorkflowPhase>? PhaseObserver { get; init; }

    /// <summary>Optional read-only ordered stage observer; exceptions never affect authorization/execution.</summary>
    public Action<WorkflowStageEvent>? StageObserver { get; init; }

    /// <summary>Configured provider/model label for the planner when a model is genuinely used; never used on fallback.</summary>
    public string? ConfiguredPlannerModel { get; init; }

    /// <summary>
    /// Configured per-deployment plan action budget. The library default is 5
    /// (spec 5.3); the reference workflow configuration uses 6 because it
    /// launches three independent sample processes plus publish/arrange/summarize.
    /// </summary>
    public int MaxActionsPerPlan { get; init; } = 6;

    public ExecutionOptions Execution { get; init; } = new();

    public bool PreferCloudForPublicSummaries { get; init; }

    /// <summary>DeterministicPreferred by default; CloudPreferred only in an explicit demo opt-in.</summary>
    public PlanGenerationMode PlanningMode { get; init; } = PlanGenerationMode.DeterministicPreferred;
}
