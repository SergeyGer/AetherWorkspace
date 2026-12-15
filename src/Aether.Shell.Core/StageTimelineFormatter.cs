using System.Globalization;
using Aether.Contracts.Models;

namespace Aether.Shell.Core;

/// <summary>Formats genuine ordered stage events for the read-only timeline view and capture evidence.</summary>
public static class StageTimelineFormatter
{
    public static string Format(IReadOnlyList<WorkflowStageEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Count == 0)
        {
            return "No stage events recorded yet.";
        }

        var ordered = events.OrderBy(item => item.Sequence).ToArray();
        // The visible header above the box carries the read-only/recorded disclosure; keep the
        // content to the run header plus event rows so all stages fit without scrolling.
        var lines = new List<string>
        {
            $"run={ordered[0].RunId} trace={ordered[0].TraceId}",
        };
        foreach (var item in ordered)
        {
            var usedModel = item.UsedModel is null ? "-" : item.UsedModel.Value ? "true" : "false";
            lines.Add(
                FormattableString.Invariant(
                    $"{item.Sequence,2} | {item.ObservedUtc.UtcDateTime:HH:mm:ss.fff}Z | {item.Stage.ToString().ToUpperInvariant()} | {item.Outcome.ToString().ToUpperInvariant()} | plan={item.PlanId ?? "-"} | planner={item.PlannerProvider ?? "-"} | usedModel={usedModel} | model={item.ProviderModel ?? "-"} | code={item.ReasonCode ?? "-"}"));
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Minimal parser used by tests/evidence; returns null when a line is not an event row.</summary>
    public static bool TryParseEventLine(string line, out StageTimelineRow row)
    {
        row = default!;
        if (string.IsNullOrWhiteSpace(line) || !line.Contains(" | ", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = line.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 9 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence))
        {
            return false;
        }

        row = new StageTimelineRow(
            sequence,
            parts[1],
            parts[2],
            parts[3],
            parts[4].Replace("plan=", "", StringComparison.Ordinal),
            parts[5].Replace("planner=", "", StringComparison.Ordinal),
            parts[6].Replace("usedModel=", "", StringComparison.Ordinal),
            parts[7].Replace("model=", "", StringComparison.Ordinal),
            parts[8].Replace("code=", "", StringComparison.Ordinal));
        return true;
    }
}

public sealed record StageTimelineRow(
    int Sequence,
    string TimeUtc,
    string Stage,
    string Outcome,
    string PlanId,
    string Planner,
    string UsedModel,
    string Model,
    string Code);
