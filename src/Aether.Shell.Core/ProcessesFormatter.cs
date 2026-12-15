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
            "Local transport: " + (string.IsNullOrWhiteSpace(transport) ? "not connected" : transport),
            "Selection mode: " + selectionMode,
            FormattableString.Invariant(
                $"Runtime observed: {projection.ObservedAtUtc.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC{(projection.IsStale ? " (STALE)" : " (fresh)")}"),
        };
        if (!string.IsNullOrWhiteSpace(configurationHint))
        {
            lines.Add(configurationHint);
        }

        if (evidence is not null)
        {
            lines.Add("--- Last run (historical) ---");
            lines.Add("Trace: " + (evidence.TraceId ?? "n/a"));
            lines.Add("Planner: " + (evidence.PlannerProvider ?? "n/a")
                      + " (usedModel=" + (evidence.UsedModel ? "true" : "false")
                      + ", providerModel=" + (evidence.ProviderModel ?? "none") + ")");
            lines.Add("Plan: " + (evidence.PlanId ?? "n/a"));
            lines.Add("Result: " + (evidence.Success switch
            {
                true => "success",
                false => "denied/failed " + (evidence.DenialCode ?? ""),
                null => "no terminal result yet",
            }));
        }

        lines.Add("--- Current applications (broker state; never inferred from historical PIDs) ---");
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
            lines.Add("--- Historical execution-result PIDs (not current health) ---");
            foreach (var pair in executionPids.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                lines.Add($"  {pair.Key}  last-execution-pid={pair.Value.ToString(CultureInfo.InvariantCulture)}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}
