namespace Aether.Shell.Core;

/// <summary>Requested planner configuration, separate from the actual run's provenance.</summary>
public sealed record PlannerConfiguration(
    bool LlmAssisted,
    string Classification,
    bool ExternalConsent,
    string ProviderId,
    string Model,
    bool IsCloud,
    bool Configured,
    bool Valid,
    string? ConfigurationError);

public static class PlannerStatus
{
    public static string DescribeConfiguration(PlannerConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var mode = configuration.LlmAssisted ? "LLM-assisted" : "Deterministic (offline)";
        var consent = configuration.ExternalConsent ? "on" : "off";
        var prefix = $"Configuration: requested={mode}; classification={configuration.Classification}; externalConsent={consent}";
        if (!configuration.LlmAssisted)
        {
            return prefix + "; provider=deterministic-grammar (no model call).";
        }

        if (!string.Equals(configuration.Classification, "PUBLIC", StringComparison.OrdinalIgnoreCase))
        {
            return prefix + "; cloud path blocked: PUBLIC classification required; provider not called.";
        }

        if (!configuration.IsCloud)
        {
            if (string.Equals(configuration.ProviderId, "deterministic", StringComparison.OrdinalIgnoreCase))
            {
                return prefix + "; LLM mode blocked: no model provider is configured (provider=deterministic-grammar); no model call.";
            }

            return configuration.Valid
                ? prefix + $"; provider={configuration.ProviderId}/{configuration.Model} (local model, ready)."
                : prefix + $"; provider={configuration.ProviderId}/{configuration.Model} (local provider not ready; check provider configuration).";
        }

        if (!configuration.ExternalConsent)
        {
            return prefix + "; cloud path blocked: external consent off; provider not called.";
        }

        if (!configuration.Valid)
        {
            return prefix + $"; provider={configuration.ProviderId}/{configuration.Model} (not ready; check provider configuration).";
        }

        return prefix + $"; provider={configuration.ProviderId}/{configuration.Model} (ready).";
    }

    /// <summary>Actual planner/provider/model from the run; never presents configured model as used on fallback.</summary>
    public static string DescribeActual(
        string plannerProvider,
        bool usedModel,
        string? configuredProviderModel,
        bool fallback = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plannerProvider);
        var planner = plannerProvider;
        var providerModel = usedModel && !string.IsNullOrWhiteSpace(configuredProviderModel)
            ? configuredProviderModel!.Trim()
            : "none";
        var fallbackNote = fallback ? "; fallback=deterministic after provider attempt" : "";
        return $"actual: planner={planner}; usedModel={(usedModel ? "true" : "false")}; providerModel={providerModel}{fallbackNote}.";
    }

    public static string ActualProviderModel(bool usedModel, string? configuredProviderModel) =>
        usedModel && !string.IsNullOrWhiteSpace(configuredProviderModel) ? configuredProviderModel!.Trim() : "none";
}
