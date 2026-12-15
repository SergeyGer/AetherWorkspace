using Aether.Contracts.Models;
using Aether.Shell.Core;
using Xunit;

namespace Aether.Shell.Core.Tests;

public class StageTimelineFormatterTests
{
    [Fact]
    public void FormatsRealEventsAndParsesOrderedRows()
    {
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var events = new[]
        {
            new WorkflowStageEvent("run-1", "0123456789abcdef0123456789abcdef", "plan-1", 1, WorkflowStage.Validating, WorkflowStageOutcome.Started, null, now, "cloud-plan", true, "openai/gpt-4o-mini"),
            new WorkflowStageEvent("run-1", "0123456789abcdef0123456789abcdef", "plan-1", 2, WorkflowStage.Validating, WorkflowStageOutcome.Succeeded, null, now.AddMilliseconds(5), "cloud-plan", true, "openai/gpt-4o-mini"),
            new WorkflowStageEvent("run-1", "0123456789abcdef0123456789abcdef", "plan-1", 3, WorkflowStage.Authorizing, WorkflowStageOutcome.Succeeded, null, now.AddMilliseconds(8), "cloud-plan", true, "openai/gpt-4o-mini"),
        };

        var text = StageTimelineFormatter.Format(events);
        var rows = text.Split(Environment.NewLine).Select(line => StageTimelineFormatter.TryParseEventLine(line, out var row) ? row : null).Where(row => row is not null).ToArray();

        Assert.StartsWith("run=run-1 trace=0123456789abcdef0123456789abcdef", text);
        Assert.Equal(3, rows.Length);
        Assert.Equal([1, 2, 3], rows.Select(row => row!.Sequence));
        Assert.Equal("VALIDATING", rows[0]!.Stage);
        Assert.Equal("SUCCEEDED", rows[1]!.Outcome);
        Assert.Equal("cloud-plan", rows[2]!.Planner);
        Assert.Equal("true", rows[2]!.UsedModel);
        Assert.Equal("openai/gpt-4o-mini", rows[2]!.Model);
    }
}
