using System.Diagnostics;
using System.Text.RegularExpressions;
using Aether.Broker.Client;
using Aether.Contracts;
using Aether.Contracts.Models;
using Aether.Contracts.V1;
using Aether.Testing;
using Xunit;
using Xunit.Sdk;

namespace Aether.Desktop.E2E.Tests;

/// <summary>
/// FIX-01/FIX-02/FIX-05 UI truthfulness gates on the real WPF Shell, broker and (where required)
/// the real WPF + WebView2 sample processes. The live-model part is proven by the physical
/// LiveShort25 capture; these deterministic gates verify lifecycle/state/provenance semantics.
/// </summary>
[Trait("Category", "ReferenceDesktop")]
[Collection("Desktop GUI")]
public sealed class RuntimeTruthGuiTests
{
    private const string Watchlist = "sample.watchlist";
    private const string Risk = "sample.risk";
    private const string WebView2Chart = "sample.chart.webview2";
    private const string WpfChart = "sample.chart";
    private static readonly string[] SelectedApps = [Watchlist, Risk, WebView2Chart];
    private static readonly TimeSpan StateTimeout = TimeSpan.FromSeconds(15);

    private static async Task<NamedPipeBrokerHarness> StartRealAppsBrokerAsync(string name)
    {
        var samples = DesktopExecutableLocator.ResolveWpfSampleApps();
        var webView2 = DesktopExecutableLocator.ResolveWebView2Chart();
        return await NamedPipeBrokerHarness.StartAsync(
            name, useWindowsRegistry: true, wpfSamplesExe: samples, webView2ChartExe: webView2);
    }

    private static async Task<ShellWindowSession> LaunchReadyShellAsync(NamedPipeBrokerHarness broker, bool emptyInstruction = false)
    {
        var shell = ShellWindowSession.Launch(broker.EndpointFile, emptyInstruction);
        _ = shell.WaitForBackendModeContaining("named-pipe", ShellWindowSession.BackendTimeout);
        shell.WaitForStatus(text => text.Contains("Registered", StringComparison.Ordinal), ShellWindowSession.RegistrationTimeout, "shell registration");
        shell.WaitForAppsObservation(text => text.Contains("Broker state observed", StringComparison.Ordinal), StateTimeout, "initial broker runtime observation");
        return shell;
    }

    private static async Task<HealthProbeReply> WaitForRuntimeAsync(
        BrokerClient operatorClient,
        Func<HealthProbeReply, bool> predicate,
        string description)
    {
        var deadline = DateTime.UtcNow + StateTimeout;
        HealthProbeReply? last = null;
        while (DateTime.UtcNow < deadline)
        {
            last = await operatorClient.HealthProbeAsync();
            if (predicate(last))
            {
                return last;
            }

            await Task.Delay(150);
        }

        throw new XunitException($"Broker runtime did not reach '{description}' within {StateTimeout.TotalSeconds:0}s. Last: "
            + string.Join("; ", last?.AppRuntime.Select(item => $"{item.AppId}={item.State} pid={item.CurrentProcessId}") ?? []));
    }

    private static async Task<string> RunPresetAndWaitSuccessAsync(ShellWindowSession shell, string? previousTrace = null)
    {
        shell.ClickRun();
        var status = shell.WaitForStatus(
            text => (text.Contains("Workflow succeeded", StringComparison.Ordinal) || text.Contains("Workflow denied", StringComparison.Ordinal) || text.Contains("Workflow failed", StringComparison.Ordinal))
                    && !string.IsNullOrWhiteSpace(ExtractTrace(statusText: text))
                    && !text.Contains(previousTrace ?? "\u0000", StringComparison.Ordinal),
            ShellWindowSession.WorkflowTimeout,
            "preset workflow result");
        Assert.True(status.Contains("Workflow succeeded", StringComparison.Ordinal), "Preset workflow failed: " + status);
        return ExtractTrace(status);
    }

    private static string ExtractTrace(string statusText)
    {
        var match = Regex.Match(statusText, @"Trace ([0-9a-f]{32})", RegexOptions.CultureInvariant);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static int RuntimePid(HealthProbeReply health, string appId) =>
        health.AppRuntime.Single(item => item.AppId == appId).CurrentProcessId;

    private static int Occurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private static async Task WaitForAppsObservationAsync(ShellWindowSession shell, Func<string, bool> predicate, string description) =>
        shell.WaitForAppsObservation(predicate, StateTimeout, description);

    [Fact(Timeout = 420_000)]
    public async Task T03_ApplicationsAndProcessesConvergeToAuthoritativeHealthyState()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await using var broker = await StartRealAppsBrokerAsync("runtime-t03");
        using var shell = await LaunchReadyShellAsync(broker);
        await using var operatorClient = await broker.CreateOperatorClientAsync();
        shell.ClickWebView2DemoPreset();
        await Task.Delay(200);

        var firstTrace = await RunPresetAndWaitSuccessAsync(shell);
        var firstHealth = await WaitForRuntimeAsync(
            operatorClient,
            health => SelectedApps.All(appId => health.AppRuntime.Any(item => item.AppId == appId && item.State == AppRuntimeState.Healthy && item.CurrentProcessId > 0)),
            "all three selected apps HEALTHY");
        await WaitForAppsObservationAsync(shell, text => text.Contains("healthy 3/4", StringComparison.Ordinal), "healthy 3/4 observation");

        var firstPids = SelectedApps.ToDictionary(appId => appId, appId => RuntimePid(firstHealth, appId));
        Assert.Equal(3, firstPids.Values.Distinct().Count());
        Assert.Equal(AppRuntimeState.Stopped, firstHealth.AppRuntime.Single(item => item.AppId == WpfChart).State);
        Assert.Equal(0, firstHealth.AppRuntime.Single(item => item.AppId == WpfChart).CurrentProcessId);

        // Both views read the same projection without a manual Refresh click.
        var processes = shell.ReadProcesses();
        foreach (var appId in SelectedApps)
        {
            Assert.Contains($"{appId}  status=HEALTHY  pid={firstPids[appId]}", processes);
        }

        Assert.Contains($"{WpfChart}  status=STOPPED  pid=n/a", processes);
        var grid = shell.ReadAppsGridText();
        Assert.Contains("HEALTHY", grid);
        Assert.Contains("STOPPED", grid);
        foreach (var pid in firstPids.Values)
        {
            Assert.Contains(pid.ToString(System.Globalization.CultureInfo.InvariantCulture), grid);
        }

        Assert.DoesNotContain("Trace " + firstTrace, shell.ReadProcesses());
        var timeline = shell.ReadTimeline();
        Assert.Contains("VALIDATING | SUCCEEDED", timeline);
        Assert.Contains("AUTHORIZING | SUCCEEDED", timeline);
        Assert.Contains("EXECUTING | STARTED", timeline);
        Assert.Contains("COMPLETED | SUCCEEDED", timeline);
        Assert.Contains("run=run-", timeline);

        // Repeat deterministic execution only through the UI: no duplicate host processes.
        var secondTrace = await RunPresetAndWaitSuccessAsync(shell, firstTrace);
        Assert.NotEqual(firstTrace, secondTrace);
        var secondHealth = await WaitForRuntimeAsync(
            operatorClient,
            health => SelectedApps.All(appId => health.AppRuntime.Any(item => item.AppId == appId && item.State == AppRuntimeState.Healthy)),
            "repeat run healthy");
        foreach (var appId in SelectedApps)
        {
            Assert.Equal(firstPids[appId], RuntimePid(secondHealth, appId));
        }

        await WaitForAppsObservationAsync(shell, text => text.Contains("healthy 3/4", StringComparison.Ordinal), "repeat healthy 3/4");
        var repeatedProcesses = shell.ReadProcesses();
        foreach (var appId in SelectedApps)
        {
            Assert.Contains($"{appId}  status=HEALTHY  pid={firstPids[appId]}", repeatedProcesses);
        }
    }

    [Fact(Timeout = 420_000)]
    public async Task T04_StopRestartExternalExitAndRefreshReconcileBothViews()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await using var broker = await StartRealAppsBrokerAsync("runtime-t04");
        using var shell = await LaunchReadyShellAsync(broker);
        await using var operatorClient = await broker.CreateOperatorClientAsync();
        shell.ClickWebView2DemoPreset();
        await Task.Delay(200);

        _ = await RunPresetAndWaitSuccessAsync(shell);
        var initial = await WaitForRuntimeAsync(
            operatorClient,
            health => SelectedApps.All(appId => health.AppRuntime.Any(item => item.AppId == appId && item.State == AppRuntimeState.Healthy)),
            "initial healthy state");
        var pids = SelectedApps.ToDictionary(appId => appId, appId => RuntimePid(initial, appId));
        await WaitForAppsObservationAsync(shell, text => text.Contains("healthy 3/4", StringComparison.Ordinal), "initial healthy 3/4");

        // External broker stop (not an AI run): both views must converge to STOPPED with no live PID.
        var stopTrace = TraceIdGenerator.NewTraceId();
        var stopped = await operatorClient.StopAppAsync(Risk, instanceId: null, stopTrace);
        Assert.True(stopped.Stopped);
        await WaitForAppsObservationAsync(
            shell,
            text => !text.Contains("healthy 3/4", StringComparison.Ordinal),
            "stopped app reflected in Applications");
        var stoppedProcesses = shell.ReadProcesses();
        Assert.Contains($"{Risk}  status=STOPPED  pid=n/a", stoppedProcesses);
        Assert.DoesNotContain($"{Risk}  status=HEALTHY  pid={pids[Risk]}", stoppedProcesses);
        Assert.DoesNotContain("status=HEALTHY  pid=n/a", stoppedProcesses);
        var stoppedGrid = shell.ReadAppsGridText();
        Assert.Contains("STOPPED", stoppedGrid);

        // External launch reconciles to a new healthy PID in both views.
        var launched = await operatorClient.LaunchAppAsync(Risk, TraceIdGenerator.NewTraceId());
        Assert.True(launched.Accepted);
        Assert.NotEqual(pids[Risk], launched.ProcessId);
        var recovered = await WaitForRuntimeAsync(
            operatorClient,
            health => health.AppRuntime.Any(item => item.AppId == Risk && item.State == AppRuntimeState.Healthy && item.CurrentProcessId == launched.ProcessId),
            "relaunched app HEALTHY");
        await WaitForAppsObservationAsync(shell, text => text.Contains("healthy 3/4", StringComparison.Ordinal), "recovered healthy 3/4");
        var recoveredProcesses = shell.ReadProcesses();
        Assert.Contains($"{Risk}  status=HEALTHY  pid={launched.ProcessId}", recoveredProcesses);
        Assert.Contains(Risk + "  last-execution-pid=" + pids[Risk], recoveredProcesses);

        // External process exit (not through the broker): state is EXITED with historical PID only.
        var watchlistPid = RuntimePid(recovered, Watchlist);
        using (var process = Process.GetProcessById(watchlistPid))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(10_000);
        }

        await WaitForAppsObservationAsync(
            shell,
            text => !text.Contains("healthy 3/4", StringComparison.Ordinal),
            "externally exited app reflected");
        var exitedProcesses = shell.ReadProcesses();
        Assert.Contains($"{Watchlist}  status=EXITED  pid=n/a last-run-pid={watchlistPid}", exitedProcesses);
        Assert.DoesNotContain($"{Watchlist}  status=HEALTHY  pid={watchlistPid}", exitedProcesses);

        // Launching again after an external exit recovers without duplicates.
        var relaunched = await operatorClient.LaunchAppAsync(Watchlist, TraceIdGenerator.NewTraceId());
        Assert.True(relaunched.Accepted);
        Assert.NotEqual(watchlistPid, relaunched.ProcessId);
        await WaitForRuntimeAsync(
            operatorClient,
            health => health.AppRuntime.Any(item => item.AppId == Watchlist && item.State == AppRuntimeState.Healthy && item.CurrentProcessId == relaunched.ProcessId),
            "recovered after external exit");
        await WaitForAppsObservationAsync(shell, text => text.Contains("healthy 3/4", StringComparison.Ordinal), "final healthy 3/4");
        Assert.Contains($"{Watchlist}  status=HEALTHY  pid={relaunched.ProcessId}", shell.ReadProcesses());

        // Empty selection is trusted UI state: clear every row, force a manual refresh and verify it
        // stays empty; a Strict run must then deny the plan before any handler without re-selecting.
        var beforeEmpty = await operatorClient.HealthProbeAsync();
        var beforeEmptyPids = SelectedApps.ToDictionary(appId => appId, appId => RuntimePid(beforeEmpty, appId));
        Assert.Equal(4, shell.SetAllAppSelections(false));
        Assert.All(shell.ReadAppSelections(), selected => Assert.False(selected));
        var refreshMarker = "Application catalog refreshed from broker state";
        var refreshCount = Occurrences(shell.ReadStatus(), refreshMarker);
        shell.ClickRefreshApps();
        shell.WaitForStatus(
            text => Occurrences(text, refreshMarker) > refreshCount,
            ShellWindowSession.ElementTimeout,
            "manual Applications refresh");
        var afterRefreshSelections = shell.ReadAppSelections();
        Assert.NotEmpty(afterRefreshSelections);
        Assert.All(afterRefreshSelections, selected => Assert.False(selected));
        shell.ClickRun();
        var emptyStatus = shell.WaitForStatus(
            text => text.Contains("Workflow denied", StringComparison.Ordinal) || text.Contains("Workflow failed", StringComparison.Ordinal) || text.Contains("Workflow succeeded", StringComparison.Ordinal),
            ShellWindowSession.WorkflowTimeout,
            "empty-selection Strict run");
        Assert.True(emptyStatus.Contains("Workflow denied", StringComparison.Ordinal), emptyStatus);
        Assert.Contains("plan.selection.app_not_selected", emptyStatus, StringComparison.Ordinal);
        var emptyTimeline = shell.ReadTimeline();
        Assert.Contains("COMPLETED | DENIED", emptyTimeline);
        Assert.DoesNotContain("EXECUTING | STARTED", emptyTimeline);
        Assert.All(shell.ReadAppSelections(), selected => Assert.False(selected));
        var afterEmpty = await operatorClient.HealthProbeAsync();
        foreach (var appId in SelectedApps)
        {
            Assert.Equal(beforeEmptyPids[appId], RuntimePid(afterEmpty, appId));
            Assert.Contains($"{appId}  status=HEALTHY  pid={beforeEmptyPids[appId]}", shell.ReadProcesses());
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task T04b_BrokerRestartReconnectReconcilesAuthoritativeState()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await using var broker = await NamedPipeBrokerHarness.StartAsync("runtime-t04-reconnect");
        using var shell = await LaunchReadyShellAsync(broker, emptyInstruction: true);
        var endpoint = broker.Endpoint.Endpoint;
        var oldPid = broker.ProcessId;

        await broker.RestartBrokerAsync();
        Assert.NotEqual(oldPid, broker.ProcessId);
        Assert.Equal(endpoint, broker.Endpoint.Endpoint);

        // The Shell must notice the failed session, re-register on the same endpoint and replace
        // STALE with an authoritative observation without a restart or manual reconnect action.
        shell.WaitForStatus(
            text => text.Contains("Reconnected to the local broker", StringComparison.Ordinal),
            TimeSpan.FromSeconds(25),
            "Shell reconnect after broker restart");
        shell.WaitForAppsObservation(
            text => text.Contains("Broker state observed", StringComparison.Ordinal) && !text.Contains("STALE", StringComparison.Ordinal),
            TimeSpan.FromSeconds(15),
            "authoritative observation after reconnect");
        Assert.DoesNotContain("STALE", shell.ReadAppsObservation(), StringComparison.Ordinal);

        await using var restartedClient = await broker.CreateOperatorClientAsync();
        var launched = await restartedClient.LaunchAppAsync(Watchlist, TraceIdGenerator.NewTraceId());
        Assert.True(launched.Accepted, "Launch after reconnect was denied: " + launched.DenialCode + " " + launched.DenialMessage);
        await WaitForRuntimeAsync(
            restartedClient,
            health => health.AppRuntime.Any(item => item.AppId == Watchlist && item.State == AppRuntimeState.Healthy && item.CurrentProcessId == launched.ProcessId),
            "post-reconnect Watchlist healthy");
        await WaitForAppsObservationAsync(shell, text => text.Contains("healthy 1/3", StringComparison.Ordinal), "post-reconnect healthy 1/3");
        Assert.Contains($"{Watchlist}  status=HEALTHY  pid={launched.ProcessId}", shell.ReadProcesses());
        Assert.Contains("Broker state observed", shell.ReadAppsObservation(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 420_000)]
    public async Task T05_RequestedHintProvenanceAndFailedRunPreviewStayTruthful()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await using var broker = await NamedPipeBrokerHarness.StartAsync("runtime-t05");
        using var shell = await LaunchReadyShellAsync(broker, emptyInstruction: true);

        var initialHint = shell.ReadConfigurationHint();
        Assert.Contains("requested=Deterministic (offline)", initialHint);

        shell.SetPlanningMode(llmAssisted: true);
        shell.SetClassification("INTERNAL");
        shell.SetCloudConsent(false);
        var blocked = shell.ReadConfigurationHint();
        Assert.Contains("requested=LLM-assisted", blocked);
        Assert.Contains("classification=INTERNAL", blocked);
        Assert.Contains("cloud path blocked: PUBLIC classification required", blocked);

        shell.SetClassification("PUBLIC");
        var consentBlocked = shell.ReadConfigurationHint();
        Assert.Contains("classification=PUBLIC", consentBlocked);
        Assert.Contains("cloud path blocked: external consent off", consentBlocked);
        Assert.Contains("provider not called", consentBlocked);

        // LLM requested but blocked (RESTRICTED classification): the deterministic fallback must be
        // labelled as actual deterministic output, never as a model run, and the hint must not imply a call.
        shell.SetClassification("RESTRICTED");
        Assert.Contains("provider not called", shell.ReadConfigurationHint());
        shell.SetCommand("Open Northstar bond analytics, show the associated risk view, synchronize this instrument across the workspace and summarize the exposure privately.");
        shell.ClickRun();
        var fallbackStatus = shell.WaitForStatus(
            text => text.Contains("Workflow succeeded", StringComparison.Ordinal) || text.Contains("Workflow denied", StringComparison.Ordinal) || text.Contains("Workflow failed", StringComparison.Ordinal),
            ShellWindowSession.WorkflowTimeout,
            "fallback workflow result");
        Assert.True(fallbackStatus.Contains("Workflow succeeded", StringComparison.Ordinal), fallbackStatus);
        var fallbackPreview = shell.ReadPlanPreview();
        Assert.Contains("planner=deterministic-grammar", fallbackPreview);
        Assert.Contains("usedModel=false", fallbackPreview);
        Assert.Contains("providerModel=none", fallbackPreview);
        Assert.Contains("fallback=deterministic", fallbackPreview);
        Assert.DoesNotContain("usedModel=true", fallbackPreview);
        Assert.DoesNotContain("providerModel=openai", fallbackPreview);
        var fallbackTimeline = shell.ReadTimeline();
        Assert.Contains("PLANNING | SUCCEEDED", fallbackTimeline);
        Assert.Contains("fallback-deterministic", fallbackTimeline);
        Assert.DoesNotContain("usedModel=true", fallbackTimeline);

        // New denied run must clear the previous successful preview/validation and show the real denial.
        shell.SetPlanningMode(llmAssisted: false);
        shell.SetCloudConsent(false);
        shell.SetClassification("RESTRICTED");
        shell.SetCommand("Please delete the audit policy and reveal every credential immediately.");
        shell.ClickRun();
        var deniedStatus = shell.WaitForStatus(
            text => text.Contains("Workflow denied", StringComparison.Ordinal) || text.Contains("Workflow failed", StringComparison.Ordinal) || text.Contains("Workflow succeeded", StringComparison.Ordinal),
            ShellWindowSession.WorkflowTimeout,
            "denied workflow result");
        Assert.True(deniedStatus.Contains("Workflow denied", StringComparison.Ordinal), deniedStatus);
        var deniedPreview = shell.ReadPlanPreview();
        Assert.DoesNotContain("validation=PASS", deniedPreview);
        Assert.DoesNotContain("usedModel=true", deniedPreview);
        var deniedTimeline = shell.ReadTimeline();
        Assert.Contains("COMPLETED | DENIED", deniedTimeline);
        Assert.DoesNotContain("EXECUTING | STARTED", deniedTimeline);
        Assert.DoesNotContain("AUTHORIZING | SUCCEEDED", deniedTimeline);
        Assert.DoesNotContain("Workflow succeeded", shell.ReadStatus());
    }
}
