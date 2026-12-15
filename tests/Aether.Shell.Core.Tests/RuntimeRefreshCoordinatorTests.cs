using Aether.Shell.Core;
using Xunit;

namespace Aether.Shell.Core.Tests;

public class RuntimeRefreshCoordinatorTests
{
    private static RuntimeProjection Projection(string status)
    {
        var app = new AppRuntimeView(
            "sample.watchlist", "Synthetic Watchlist", true,
            status == "HEALTHY" ? RuntimeDisplayState.Healthy : RuntimeDisplayState.Stopped,
            status, status == "HEALTHY" ? "inst-1" : null,
            status == "HEALTHY" ? 3920 : 0, status == "HEALTHY" ? 0 : 3920, null,
            status == "HEALTHY", null, DateTimeOffset.UtcNow, TimeSpan.Zero, false);
        return new RuntimeProjection([app], DateTimeOffset.UtcNow, false, null);
    }

    [Fact]
    public void SlowOlderSnapshotCannotOverwriteNewerStop()
    {
        var coordinator = new RuntimeRefreshCoordinator();
        var slowHealthyGeneration = coordinator.BeginRefresh();
        var newerStopGeneration = coordinator.BeginRefresh();

        var slowHealthy = Projection("HEALTHY");
        var newerStopped = Projection("STOPPED");

        Assert.False(coordinator.TryCommit(slowHealthyGeneration, slowHealthy, out var rejected));
        Assert.Null(rejected);
        Assert.True(coordinator.TryCommit(newerStopGeneration, newerStopped, out var committed));
        Assert.Equal("STOPPED", committed!.Apps[0].StatusText);
        Assert.Equal(0, committed.Apps[0].CurrentPid);
        Assert.Equal(3920, committed.Apps[0].LastPid);
        Assert.False(coordinator.TryCommit(slowHealthyGeneration, slowHealthy, out _));
    }

    [Fact]
    public void RestartGenerationWinsAndInvalidateRejectsInFlight()
    {
        var coordinator = new RuntimeRefreshCoordinator();
        var first = coordinator.BeginRefresh();
        var restart = coordinator.BeginRefresh();

        Assert.True(coordinator.TryCommit(restart, Projection("HEALTHY"), out _));
        Assert.False(coordinator.TryCommit(first, Projection("STOPPED"), out _));
        coordinator.Invalidate();
        Assert.False(coordinator.IsCurrent(restart));
        Assert.False(coordinator.TryCommit(restart, Projection("STOPPED"), out _));
    }
}
