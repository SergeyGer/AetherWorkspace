using System.Globalization;

namespace Aether.Shell.Core;

/// <summary>Historical run evidence shown separately from current broker state.</summary>
public sealed record ProcessRunEvidence(
    string? TraceId,
    string? PlanId,
    string? PlannerProvider,
    bool UsedModel,
    string? ProviderModel,
    bool? Success,
    string? DenialCode,
    IReadOnlyDictionary<string, int>? ExecutionPids);

public static class ProcessesFormatter
{
    public static string Format(
        RuntimeProjection projection,
        string transport,
        string selectionMode,
        ProcessRunEvidence? evidence,
        string? configurationHint)
    {
        ArgumentNullException.ThrowIfNull(projection);
        var lines = new List<string>
        {
            "Local transport: " + (string.IsNullOrWhiteSpace(transport) ? "not connected" : transport)
            + " | Selection mode: " + selectionMode
            + FormattableString.Invariant(
                $" | Runtime observed: {projection.ObservedAtUtc.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC{(projection.IsStale ? " (STALE)" : " (fresh)")}"),
        };
        if (!string.IsNullOrWhiteSpace(configurationHint))
        {
            lines.Add("Requested: " + CompactConfiguration(configurationHint));
        }

        if (evidence is not null)
        {
            // Historical run evidence is labelled and kept above the live app list so the visible
            // Processes panel shows transport, requested mode, trace, planner/model, result and the
            // current authoritative app PIDs without scrolling.
            lines.Add(
                "Last run (historical): Trace: " + (evidence.TraceId ?? "n/a")
                + " | Plan: " + (evidence.PlanId ?? "n/a")
                + " | Result: " + (evidence.Success switch
                {
                    true => "success",
                    false => "denied/failed " + (evidence.DenialCode ?? ""),
                    null => "no terminal result yet",
                }));
            lines.Add("Planner: " + (evidence.PlannerProvider ?? "n/a")
                      + " (usedModel=" + (evidence.UsedModel ? "true" : "false")
                      + ", providerModel=" + (evidence.ProviderModel ?? "none") + ")");
        }

        lines.Add("Current applications (broker state; never inferred from historical PIDs):");
        foreach (var app in projection.Apps.OrderBy(app => app.AppId, StringComparer.Ordinal))
        {
            var pid = app.CurrentPid > 0
                ? "pid=" + app.CurrentPid.ToString(CultureInfo.InvariantCulture)
                : "pid=n/a";
            var historical = app.CurrentPid == 0 && app.LastPid > 0
                ? " last-run-pid=" + app.LastPid.ToString(CultureInfo.InvariantCulture)
                : "";
            var instance = string.IsNullOrWhiteSpace(app.InstanceId) ? "" : " instance=" + app.InstanceId;
            lines.Add($"  {app.AppId}  status={app.StatusText}  {pid}{historical}{instance}  observed={app.FreshnessText}");
        }

        if (projection.Error is not null)
        {
            lines.Add("Runtime note: " + projection.Error);
        }

        if (evidence?.ExecutionPids is { Count: > 0 } executionPids)
        {
            lines.Add("Historical execution-result PIDs (not current health):");
            foreach (var pair in executionPids.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                lines.Add($"  {pair.Key}  last-execution-pid={pair.Value.ToString(CultureInfo.InvariantCulture)}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string CompactConfiguration(string hint)
    {
        var compact = hint.Trim();
        if (compact.StartsWith("Configuration: ", StringComparison.Ordinal))
        {
            compact = compact["Configuration: ".Length..];
        }

        compact = compact
            .Replace("requested=", "", StringComparison.Ordinal)
            .Replace("classification=", "", StringComparison.Ordinal)
            .Replace("externalConsent=", "consent=", StringComparison.Ordinal);
        return compact.TrimEnd('.', ' ');
    }
}
