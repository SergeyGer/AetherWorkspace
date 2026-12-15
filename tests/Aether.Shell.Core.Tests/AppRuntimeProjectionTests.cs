using Aether.Contracts.V1;
using Aether.Shell.Core;
using Xunit;

namespace Aether.Shell.Core.Tests;

public class AppRuntimeProjectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(2);

    private static SnapshotReply Catalog() => new()
    {
        Apps =
        {
            new AppSummary { AppId = "sample.watchlist", DisplayName = "Synthetic Watchlist", Launchable = true },
            new AppSummary { AppId = "sample.risk", DisplayName = "Synthetic Risk View", Launchable = true },
            new AppSummary { AppId = "sample.chart", DisplayName = "Synthetic Bond Chart", Launchable = true },
            new AppSummary { AppId = "sample.chart.webview2", DisplayName = "Synthetic Bond Chart (WebView2)", Launchable = true },
        },
    };

    private static HealthProbeReply Health(params AppRuntimeSnapshot[] runtimes)
    {
        var reply = new HealthProbeReply { ObservedUnixMs = Now.ToUnixTimeMilliseconds() };
        reply.AppRuntime.AddRange(runtimes);
        return reply;
    }

    private static AppRuntimeSnapshot Runtime(
        string appId,
        AppRuntimeState state,
        int currentPid = 0,
        int lastPid = 0,
        bool registered = false,
        string instanceId = "") => new()
    {
        AppId = appId,
        DisplayName = appId,
        Launchable = true,
        State = state,
        CurrentProcessId = currentPid,
        LastProcessId = lastPid,
        Registered = registered,
        InstanceId = instanceId,
        ObservedUnixMs = Now.ToUnixTimeMilliseconds(),
        StateReason = state.ToString(),
    };

    [Fact]
    public void HealthyRequiresConfirmedRegistrationAndCurrentPid()
    {
        var health = Health(
            Runtime("sample.watchlist", AppRuntimeState.Healthy, currentPid: 3920, registered: true, instanceId: "inst-w"),
            Runtime("sample.risk", AppRuntimeState.Healthy, currentPid: 3921, registered: true, instanceId: "inst-r"),
            Runtime("sample.chart.webview2", AppRuntimeState.Healthy, currentPid: 3922, registered: true, instanceId: "inst-w2"),
            Runtime("sample.chart", AppRuntimeState.Stopped));

        var projection = AppRuntimeProjector.Project(Catalog(), health, Now, StaleAfter,
            lastExecutionPids: new Dictionary<string, int> { ["sample.watchlist"] = 3920 });

        var watchlist = projection.Find("sample.watchlist")!;
        Assert.Equal(RuntimeDisplayState.Healthy, watchlist.State);
        Assert.Equal("HEALTHY", watchlist.StatusText);
        Assert.Equal(3920, watchlist.CurrentPid);
        Assert.Equal("3920", watchlist.PidText);
        Assert.Equal(3920, watchlist.LastExecutionPid);
        Assert.True(watchlist.Registered);
        Assert.Equal("HEALTHY", projection.Find("sample.risk")!.StatusText);
        Assert.Equal("STOPPED", projection.Find("sample.chart")!.StatusText);
        Assert.Equal(0, projection.Find("sample.chart")!.CurrentPid);
        Assert.False(projection.IsStale);
        Assert.False(projection.Find("sample.chart.webview2")!.IsStale);
    }

    [Fact]
    public void StartingIsNeverPromotedToHealthy()
    {
        var health = Health(Runtime("sample.watchlist", AppRuntimeState.Starting, currentPid: 5000, registered: false, instanceId: "inst-start"));
        var projection = AppRuntimeProjector.Project(Catalog(), health, Now, StaleAfter);
        var app = projection.Find("sample.watchlist")!;

        Assert.Equal(RuntimeDisplayState.Starting, app.State);
        Assert.Equal("STARTING", app.StatusText);
        Assert.Equal(5000, app.CurrentPid);
        Assert.False(app.Registered);
    }

    [Fact]
    public void StoppedAndExitedNeverExposeAHistoricalPidAsCurrent()
    {
        var health = Health(
            Runtime("sample.watchlist", AppRuntimeState.Stopped, currentPid: 999, lastPid: 321, registered: false),
            Runtime("sample.risk", AppRuntimeState.Exited, currentPid: 777, lastPid: 555, registered: false),
            Runtime("sample.chart.webview2", AppRuntimeState.Stopped),
            Runtime("sample.chart", AppRuntimeState.Stopped));

        var projection = AppRuntimeProjector.Project(Catalog(), health, Now, StaleAfter);

        var stopped = projection.Find("sample.watchlist")!;
        Assert.Equal(0, stopped.CurrentPid);
        Assert.False(stopped.HasCurrentPid);
        Assert.Equal(321, stopped.LastPid);
        Assert.Equal("last 321", stopped.PidText);

        var exited = projection.Find("sample.risk")!;
        Assert.Equal(0, exited.CurrentPid);
        Assert.Equal(555, exited.LastPid);
        Assert.Equal(RuntimeDisplayState.Exited, exited.State);
        Assert.Equal("EXITED", exited.StatusText);

        Assert.All(projection.Apps, app => Assert.False(app.HasCurrentPid));
    }

    [Fact]
    public void UnresponsiveKeepsVerifiedCurrentPidAndUnknownDoesNotClaimHealth()
    {
        var health = Health(
            Runtime("sample.watchlist", AppRuntimeState.Unresponsive, currentPid: 222, registered: true, instanceId: "inst-u"),
            Runtime("sample.risk", AppRuntimeState.Unknown, currentPid: 333, registered: true, instanceId: "inst-u2"),
            Runtime("sample.chart.webview2", AppRuntimeState.Healthy, currentPid: 0, registered: true),
            Runtime("sample.chart", AppRuntimeState.Stopped));

        var projection = AppRuntimeProjector.Project(Catalog(), health, Now, StaleAfter);

        var unresponsive = projection.Find("sample.watchlist")!;
        Assert.Equal("UNRESPONSIVE", unresponsive.StatusText);
        Assert.Equal(222, unresponsive.CurrentPid);

        var unknown = projection.Find("sample.risk")!;
        Assert.Equal("UNKNOWN", unknown.StatusText);
        Assert.Equal(333, unknown.CurrentPid);
        Assert.NotEqual("HEALTHY", unknown.StatusText);

        var contradictory = projection.Find("sample.chart.webview2")!;
        Assert.Equal("UNKNOWN", contradictory.StatusText);
        Assert.Equal(0, contradictory.CurrentPid);
        Assert.Equal(0, contradictory.LastExecutionPid ?? 0);
    }

    [Fact]
    public void StaleObservationAndDisconnectNeverClaimHealthyOrStopped()
    {
        var old = new HealthProbeReply { ObservedUnixMs = Now.AddSeconds(-10).ToUnixTimeMilliseconds() };
        old.AppRuntime.Add(new AppRuntimeSnapshot
        {
            AppId = "sample.watchlist",
            State = AppRuntimeState.Healthy,
            CurrentProcessId = 444,
            Registered = true,
            InstanceId = "inst-old",
            ObservedUnixMs = Now.AddSeconds(-10).ToUnixTimeMilliseconds(),
        });
        old.AppRuntime.Add(new AppRuntimeSnapshot
        {
            AppId = "sample.risk",
            State = AppRuntimeState.Stopped,
            ObservedUnixMs = Now.AddSeconds(-10).ToUnixTimeMilliseconds(),
        });

        var projection = AppRuntimeProjector.Project(Catalog(), old, Now, StaleAfter);

        Assert.True(projection.IsStale);
        Assert.All(projection.Apps, app => Assert.Equal("STALE", app.StatusText));
        Assert.All(projection.Apps, app => Assert.Equal(0, app.CurrentPid));
        var watchlist = projection.Find("sample.watchlist")!;
        Assert.Equal(444, watchlist.LastPid);
        Assert.Equal("last 444", watchlist.PidText);
        Assert.True(watchlist.IsStale);

        var disconnected = projection.AsStale(Now.AddSeconds(5), "broker disconnected");
        Assert.True(disconnected.IsStale);
        Assert.All(disconnected.Apps, app => Assert.Equal("STALE", app.StatusText));
        Assert.All(disconnected.Apps, app => Assert.Equal(0, app.CurrentPid));
        Assert.Equal(444, disconnected.Find("sample.watchlist")!.LastPid);
    }

    [Fact]
    public void MissingHealthEntryIsUnknownOrStaleNotStopped()
    {
        var health = Health(Runtime("sample.watchlist", AppRuntimeState.Stopped));
        var projection = AppRuntimeProjector.Project(Catalog(), health, Now, StaleAfter);
        var risk = projection.Find("sample.risk")!;

        Assert.NotEqual("STOPPED", risk.StatusText);
        Assert.Equal("STALE", risk.StatusText);
        Assert.True(risk.IsStale);
        Assert.False(risk.HasCurrentPid);

        var empty = AppRuntimeProjector.Project(Catalog(), new HealthProbeReply(), Now, StaleAfter);
        Assert.True(empty.IsStale);
        Assert.All(empty.Apps, app => Assert.NotEqual("HEALTHY", app.StatusText));
        Assert.All(empty.Apps, app => Assert.Equal(0, app.CurrentPid));
    }

    [Fact]
    public void ProcessesViewUsesOneProjectionAndLabelsHistoricalPids()
    {
        var health = Health(
            Runtime("sample.watchlist", AppRuntimeState.Healthy, currentPid: 3920, registered: true, instanceId: "inst-w"),
            Runtime("sample.risk", AppRuntimeState.Healthy, currentPid: 28636, registered: true, instanceId: "inst-r"),
            Runtime("sample.chart.webview2", AppRuntimeState.Healthy, currentPid: 15416, registered: true, instanceId: "inst-w2"),
            Runtime("sample.chart", AppRuntimeState.Stopped));
        var projection = AppRuntimeProjector.Project(Catalog(), health, Now, StaleAfter,
            lastExecutionPids: new Dictionary<string, int> { ["sample.watchlist"] = 3920, ["sample.risk"] = 28636, ["sample.chart.webview2"] = 15416 });
        var evidence = new ProcessRunEvidence(
            "0123456789abcdef0123456789abcdef", "plan-1", "cloud-plan", true, "openai/gpt-4o-mini", true, null,
            new Dictionary<string, int> { ["sample.watchlist"] = 3920, ["sample.risk"] = 28636, ["sample.chart.webview2"] = 15416 });

        var text = ProcessesFormatter.Format(projection, "named-pipe", "Strict", evidence, "Configuration: requested=LLM-assisted");

        Assert.Contains("Local transport: named-pipe", text);
        Assert.DoesNotContain("Broker endpoint", text);
        Assert.Contains("sample.watchlist  status=HEALTHY  pid=3920", text);
        Assert.Contains("sample.risk  status=HEALTHY  pid=28636", text);
        Assert.Contains("sample.chart.webview2  status=HEALTHY  pid=15416", text);
        Assert.Contains("sample.chart  status=STOPPED  pid=n/a", text);
        Assert.DoesNotContain("status=HEALTHY  pid=n/a", text);
        Assert.Contains("Historical execution-result PIDs", text);
        Assert.Contains("Trace: 0123456789abcdef0123456789abcdef", text);
        Assert.Contains("Planner: cloud-plan (usedModel=true, providerModel=openai/gpt-4o-mini)", text);
        Assert.Contains("Requested: LLM-assisted", text);
        // Visible hierarchy: transport/requested/last-run, then live apps, then historical execution PIDs.
        Assert.True(text.IndexOf("Local transport:", StringComparison.Ordinal) < text.IndexOf("Current applications", StringComparison.Ordinal));
        Assert.True(text.IndexOf("Current applications", StringComparison.Ordinal) < text.IndexOf("Historical execution-result PIDs", StringComparison.Ordinal));
    }
}
