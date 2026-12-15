using System.Diagnostics;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using Aether.Broker.Client;
using Aether.Contracts;
using Aether.Contracts.Broker;
using Aether.Contracts.V1;
using Aether.Security.Audit;
using Aether.Shell.Core;
using Aether.Testing;
using FlaUI.Core.AutomationElements;
using Xunit;
using Xunit.Sdk;

namespace Aether.Desktop.E2E.Tests;

/// <summary>
/// Windows reference-desktop end-to-end tests (v3.0 Addendum A01, WT-04-01/02).
/// </summary>
/// <remarks>
/// <para>
/// Each test starts the real <c>Aether.BrokerApp</c> over a Windows named pipe, launches
/// the real WPF shell (<c>Aether.Shell.exe</c>) with <c>AETHER_ENDPOINT_FILE</c> pointing at
/// the broker handshake file, drives the window through FlaUI/UIA3, runs the default
/// RESTRICTED reference workflow and then correlates the UI result with the broker's own
/// audit chain, child-process logs and an authenticated operator client.
/// </para>
/// <para>
/// This project is not part of <c>AetherWorkspace.slnx</c> and is never executed by the
/// Linux CI job. On a non-Windows host both facts return immediately: a cross-build proves
/// compilation only and is not UI evidence. A Windows host must be an interactive,
/// unlocked desktop session; locked-session runs are recorded as <c>SKIPPED_LOCKED</c> by
/// <c>tools/windows-test/Run-AetherTests.ps1</c> instead of executing these tests.
/// </para>
/// </remarks>
[Trait("Category", "ReferenceDesktop")]
[Collection("Desktop GUI")]
public sealed class DesktopGuiE2ETests
{
    private const string SuccessMarker = "Workflow succeeded";
    private const string RegistrationMarker = "Registered with broker";
    private const string PrivateSummaryMarker = "Private summary";
    private const string LocalSummaryProvider = "local-deterministic";
    private const string LocalSummaryProviderLine = "summary provider: " + LocalSummaryProvider;
    private const string ReferenceCommandPrefix = "Open Northstar bond analytics";
    private const string LayoutName = "side-by-side";

    private static readonly TimeSpan OperatorTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ChildTraceTimeout = TimeSpan.FromSeconds(20);

    [Fact(Timeout = 300_000)]
    [Trait("TestId", "WT-04-01")]
    public async Task GuiWorkflowRunsOverWindowsNamedPipes()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await using var broker = await NamedPipeBrokerHarness.StartAsync("gui-workflow");
        Assert.Equal(BrokerTransports.NamedPipe, broker.Endpoint.Transport);
        Assert.NotEmpty(broker.Endpoint.OperatorToken);

        using var shell = ShellWindowSession.Launch(broker.EndpointFile);
        var run = await RunRestrictedReferenceWorkflowAsync(shell, broker);

        // Operator-side verification: the handshake file's operator token authenticates a
        // separate BrokerClient that inspects the broker state after the GUI workflow.
        await using var operatorClient = await broker.CreateOperatorClientAsync();
        var health = await broker.WaitForAppHealthAsync(operatorClient, TestData.SampleAppIds, OperatorTimeout);
        Assert.Equal(BrokerTransports.NamedPipe, health.Transport);
        foreach (var appId in TestData.SampleAppIds)
        {
            Assert.Contains(
                health.AppHealth,
                entry => string.Equals(entry, appId + "=HEALTHY", StringComparison.Ordinal));
        }

        var snapshot = await operatorClient.GetSnapshotAsync(run.TraceId);
        Assert.Equal(broker.Endpoint.BrokerVersion, snapshot.BrokerVersion);
        Assert.Equal(Ordered(TestData.SampleAppIds), Ordered(snapshot.Apps.Where(app => app.Launchable).Select(app => app.AppId)));

        // The operator can still arrange the three reported top-level windows under the
        // workflow trace: proves the launched processes reported windows and the trace id is
        // accepted end-to-end by the broker.
        var arrangement = await WaitForAsync(
            () => operatorClient.ArrangeWindowsAsync(LayoutName, run.TraceId),
            reply => reply.Applied && reply.Layout.Placements.Count == TestData.SampleAppIds.Length,
            OperatorTimeout);
        Assert.True(
            arrangement.Applied,
            "Operator-side window arrangement was not applied by the broker." + Environment.NewLine + broker.ReadDiagnostics());
        Assert.Equal(
            Ordered(TestData.SampleAppIds),
            Ordered(arrangement.Layout.Placements.Select(placement => placement.AppId)));

        // Broker audit correlation: three successful launches (the launch audit outcome for an
        // allowlisted app is "allowed"), a context publish and a window arrangement; the
        // operator-side arrangement/publish prove the workflow trace id is accepted end-to-end.
        var audit = broker.ReadBrokerAudit();
        Assert.NotEmpty(audit);
        foreach (var appId in TestData.SampleAppIds)
        {
            Assert.Contains(
                audit,
                entry => entry.EventType == AuditEventTypes.BrokerLaunch
                    && entry.Outcome == AuditOutcomes.Allowed
                    && entry.BrokeredAppId == appId);
        }

        Assert.Contains(
            audit,
            entry => entry.EventType == AuditEventTypes.WindowArrange && entry.TraceId == run.TraceId);

        // Each of the three independent sample processes logged the workflow trace id.
        foreach (var appId in TestData.SampleAppIds)
        {
            Assert.True(
                await WaitForChildTraceAsync(broker, appId, run.TraceId, ChildTraceTimeout),
                $"The child process log for '{appId}' did not contain the workflow trace id "
                + $"'{run.TraceId}' within {ChildTraceTimeout.TotalSeconds:0}s."
                + Environment.NewLine
                + broker.ReadDiagnostics());
        }
    }

    [Fact(Timeout = 240_000)]
    [Trait("TestId", "WT-04-02")]
    [Trait("Category", "Privacy04")]
    public async Task RestrictedClassificationNeverShowsExternalProvider()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await using var broker = await NamedPipeBrokerHarness.StartAsync("privacy");
        using var shell = ShellWindowSession.Launch(broker.EndpointFile);
        var run = await RunRestrictedReferenceWorkflowAsync(shell, broker);

        // The visible route is the local IPC + deterministic local provider path.
        Assert.Contains("local IPC only", run.BackendMode, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(LocalSummaryProviderLine, run.TraceText, StringComparison.Ordinal);
        Assert.Contains("output classification: RESTRICTED", run.TraceText, StringComparison.Ordinal);
        Assert.Contains("deterministic-grammar", run.TraceText, StringComparison.Ordinal);
        Assert.Contains("usedModel=false", run.TraceText, StringComparison.Ordinal);
        Assert.Contains("chain valid=True", run.TraceText, StringComparison.Ordinal);

        // No external or cloud provider success is visible anywhere in the run surfaces.
        var combined = string.Join(
            Environment.NewLine,
            run.BackendMode,
            run.Status,
            run.Summary,
            run.TraceText);
        Assert.DoesNotContain("cloud", combined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("externalProvider", combined, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("openai", combined, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("No external provider was called", run.Summary, StringComparison.Ordinal);

        // The private summary is local, synthetic and carries no account identifiers.
        Assert.Contains(PrivateSummaryMarker, run.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("ACC-", combined, StringComparison.Ordinal);

        // The operator never opted in to cloud processing and RESTRICTED stayed selected.
        Assert.False(shell.IsCloudConsentChecked());
        Assert.Equal("RESTRICTED", shell.ReadSelectedClassification());
    }

    private static async Task<GuiWorkflowRun> RunRestrictedReferenceWorkflowAsync(
        ShellWindowSession shell,
        NamedPipeBrokerHarness broker)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(broker);

        var backendMode = shell.WaitForBackendModeContaining(BrokerTransports.NamedPipe, ShellWindowSession.BackendTimeout);
        shell.AssertCoreControlsReachable();

        var registrationStatus = shell.WaitForStatus(
            text => text.Contains(RegistrationMarker, StringComparison.Ordinal)
                || text.Contains("could not connect", StringComparison.OrdinalIgnoreCase),
            ShellWindowSession.RegistrationTimeout,
            "broker registration");
        Assert.True(
            registrationStatus.Contains(RegistrationMarker, StringComparison.Ordinal),
            "The WPF shell did not register with the named-pipe broker."
            + Environment.NewLine
            + "Status:" + Environment.NewLine
            + registrationStatus
            + Environment.NewLine
            + broker.ReadDiagnostics());

        // RESTRICTED is selected by default; make the precondition explicit and verifiable.
        shell.EnsureRestrictedClassification();
        Assert.Equal("RESTRICTED", shell.ReadSelectedClassification());
        Assert.False(shell.IsCloudConsentChecked());

        // Keep the default reference command: the reference workflow only makes sense for it.
        Assert.Contains(ReferenceCommandPrefix, shell.ReadCommand(), StringComparison.Ordinal);

        shell.ClickRun();

        var workflowStatus = shell.WaitForStatus(
            text => text.Contains(SuccessMarker, StringComparison.Ordinal) || IsTerminalFailure(text),
            ShellWindowSession.WorkflowTimeout,
            "reference workflow completion");
        Assert.True(
            workflowStatus.Contains(SuccessMarker, StringComparison.Ordinal),
            "The reference workflow did not succeed over the Windows named-pipe transport."
            + Environment.NewLine
            + "Status:" + Environment.NewLine
            + workflowStatus
            + Environment.NewLine
            + broker.ReadDiagnostics());

        var traceId = ExtractTraceId(workflowStatus);

        var summary = shell.WaitForSummary(
            text => text.Contains(PrivateSummaryMarker, StringComparison.Ordinal),
            ShellWindowSession.SummaryTimeout,
            "private local summary");
        Assert.DoesNotContain("ACC-", summary, StringComparison.Ordinal);

        var traceText = shell.WaitForTrace(
            text => text.Contains("trace: " + traceId, StringComparison.Ordinal),
            ShellWindowSession.TraceTimeout,
            "trace/audit view carrying the workflow trace id");
        Assert.DoesNotContain("ACC-", traceText, StringComparison.Ordinal);

        return new GuiWorkflowRun(backendMode, workflowStatus, summary, traceText, traceId);
    }

    private static string ExtractTraceId(string status)
    {
        const string marker = "Trace ";
        var markerIndex = status.LastIndexOf(marker, StringComparison.Ordinal);
        if (markerIndex < 0)
        {
            throw new XunitException(
                "The success status did not contain a trace id." + Environment.NewLine + status);
        }

        var traceId = status[(markerIndex + marker.Length)..].Trim();
        Assert.Equal(32, traceId.Length);
        Assert.True(
            TraceContext.IsValidTraceId(traceId),
            $"'{traceId}' is not a valid 128-bit trace id.");
        Assert.All(
            traceId,
            character => Assert.True(Uri.IsHexDigit(character), $"Trace id '{traceId}' contains non-hex character '{character}'."));
        return traceId;
    }

    private static bool IsTerminalFailure(string statusText) =>
        statusText.Contains("Workflow failed", StringComparison.Ordinal)
        || statusText.Contains("Workflow denied", StringComparison.Ordinal)
        || statusText.Contains("Workflow cancelled", StringComparison.Ordinal)
        || statusText.Contains("Cannot run", StringComparison.Ordinal);

    private static async Task<bool> WaitForChildTraceAsync(
        NamedPipeBrokerHarness broker,
        string appId,
        string traceId,
        TimeSpan timeout)
    {
        var needle = "\"traceId\":\"" + traceId + "\"";
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (broker.ReadChildLogLines(appId).Any(line => line.Contains(needle, StringComparison.Ordinal)))
            {
                return true;
            }

            await Task.Delay(250, CancellationToken.None);
        }

        return false;
    }

    private static async Task<T> WaitForAsync<T>(
        Func<Task<T>> probe,
        Func<T, bool> isComplete,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(isComplete);

        var deadline = DateTime.UtcNow + timeout;
        T last = default!;
        while (DateTime.UtcNow < deadline)
        {
            last = await probe();
            if (isComplete(last))
            {
                return last;
            }

            await Task.Delay(250, CancellationToken.None);
        }

        return last;
    }

    private static string[] Ordered(IEnumerable<string> values) =>
        values.OrderBy(value => value, StringComparer.Ordinal).ToArray();

    private sealed record GuiWorkflowRun(
        string BackendMode,
        string Status,
        string Summary,
        string TraceText,
        string TraceId);
    /// <summary>
    /// WT-04-09 regression for the packaged desktop defect: the real WPF shell runs the
    /// reference workflow against the three *real WPF* sample apps (not the headless doubles),
    /// including window arrangement and typed context delivery. The sample windows must remain
    /// open after the workflow, with broker health still HEALTHY.
    /// </summary>
    [Fact(Timeout = 360_000)]
    [Trait("TestId", "WT-04-09")]
    public async Task GuiWorkflowWithRealWpfSampleAppsKeepsWindowsOpen()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var samplesExecutable = DesktopExecutableLocator.ResolveWpfSampleApps();
        await using var broker = await NamedPipeBrokerHarness.StartAsync(
            "gui-wpf-samples",
            useWindowsRegistry: true,
            wpfSamplesExe: samplesExecutable);

        using var shell = ShellWindowSession.Launch(broker.EndpointFile);
        var run = await RunRestrictedReferenceWorkflowAsync(shell, broker);

        await Task.Delay(TimeSpan.FromSeconds(6));

        await using var operatorClient = await broker.CreateOperatorClientAsync();
        var health = await broker.WaitForAppHealthAsync(operatorClient, TestData.SampleAppIds, OperatorTimeout);
        foreach (var appId in TestData.SampleAppIds)
        {
            Assert.Contains(health.AppHealth, entry => string.Equals(entry, appId + "=HEALTHY", StringComparison.Ordinal));
        }

        var deadline = DateTime.UtcNow.AddSeconds(20);
        var live = Array.Empty<Process>();
        while (DateTime.UtcNow < deadline)
        {
            live = Process.GetProcessesByName("Aether.SampleApps").Where(process => !process.HasExited).ToArray();
            if (live.Length >= TestData.SampleAppIds.Length &&
                live.All(process =>
                {
                    process.Refresh();
                    return process.MainWindowHandle != IntPtr.Zero;
                }))
            {
                break;
            }

            await Task.Delay(250);
        }

        var diagnostics = string.Join(
            Environment.NewLine,
            new[] { $"trace: {run.TraceId}", $"live Aether.SampleApps processes: {live.Length}" }
                .Concat(live.Select(process => $"pid={process.Id} exited={process.HasExited} mainWindow=0x{process.MainWindowHandle.ToInt64():X}"))
                .Concat(Directory.Exists(broker.ChildLogDirectory)
                    ? Directory.GetFiles(broker.ChildLogDirectory, "*.log")
                        .OrderBy(path => path, StringComparer.Ordinal)
                        .SelectMany(path => new[] { "--- " + Path.GetFileName(path) + " ---" }.Concat(File.ReadAllLines(path).TakeLast(40)))
                    : ["(no child logs)"]));

        Assert.True(live.Length >= TestData.SampleAppIds.Length, "A WPF sample process exited after the reference workflow.\n" + diagnostics);
        Assert.All(live, process =>
        {
            process.Refresh();
            Assert.True(process.MainWindowHandle != IntPtr.Zero, $"WPF sample pid {process.Id} lost its main window.\n" + diagnostics);
        });
    }

    /// <summary>
    /// AW-055/AW-056 local capture scenario: runs a real named-pipe desktop workflow (Track A
    /// deterministic or Track B LLM-assisted PUBLIC), drives the real WPF sample windows for the
    /// ticker scene, holds video-friendly beats and writes a sanitized event manifest. This test is
    /// intentionally in Category=DemoCapture and is never run by CI; it is invoked only by the local
    /// Windows demo-capture harness while OBS records.
    /// </summary>
    [Fact(Timeout = 600_000)]
    [Trait("Category", "DemoCapture")]
    public async Task CaptureReferenceDemoScenario()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var scenario = Environment.GetEnvironmentVariable("AETHER_DEMO_SCENARIO") ?? "TrackA";
        var eventsPath = Environment.GetEnvironmentVariable("AETHER_DEMO_EVENTS_OUT");
        if (string.IsNullOrWhiteSpace(eventsPath))
        {
            eventsPath = Path.Combine(Path.GetTempPath(), $"aether-demo-events-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.json");
        }

        if (string.Equals(scenario, "LiveShort25", StringComparison.OrdinalIgnoreCase))
        {
            await CaptureLiveShortDemoAsync(eventsPath);
            return;
        }

        const string northstarCommand = "Open Northstar bond analytics, show the associated risk view, synchronize this instrument across the workspace and summarize the exposure privately.";
        const string vegaCommand = "Open Vega bond analytics, show the associated risk view, synchronize this instrument across the workspace and summarize the exposure privately.";
        var started = DateTimeOffset.UtcNow;
        var holdScale = double.TryParse(Environment.GetEnvironmentVariable("AETHER_DEMO_HOLD_SCALE"), out var configuredScale)
            ? Math.Clamp(configuredScale, 0.2, 3.0)
            : 1.0;
        Task Hold(double seconds) => Task.Delay(TimeSpan.FromSeconds(seconds * holdScale), CancellationToken.None);
        var events = new List<object>();
        void Mark(string name, string? detail = null) =>
            events.Add(new { name, timestampUtc = DateTimeOffset.UtcNow, detail });

        var isV151 = string.Equals(scenario, "V151", StringComparison.OrdinalIgnoreCase);
        var samplesExecutable = DesktopExecutableLocator.ResolveWpfSampleApps();
        var webView2Executable = isV151 ? DesktopExecutableLocator.ResolveWebView2Chart() : null;
        await using var broker = await NamedPipeBrokerHarness.StartAsync(
            "demo-capture-" + scenario.ToLowerInvariant(),
            useWindowsRegistry: true,
            wpfSamplesExe: samplesExecutable,
            webView2ChartExe: webView2Executable);
        using var shell = ShellWindowSession.Launch(broker.EndpointFile, emptyInstruction: isV151);

        _ = shell.WaitForBackendModeContaining("named-pipe", ShellWindowSession.BackendTimeout);
        shell.WaitForStatus(text => text.Contains("Registered", StringComparison.Ordinal), ShellWindowSession.RegistrationTimeout, "shell registration");
        Mark("shell-ready");
        await Hold(4);

        if (isV151)
        {
            shell.WaitForStatus(
                text => text.Contains("Application catalog refreshed", StringComparison.Ordinal),
                ShellWindowSession.ElementTimeout,
                "application catalog");
            shell.ClickWebView2DemoPreset();
            Mark("command-center-preset", "strict; WPF watchlist+risk+WebView2");
            await Hold(2);
            // v1.5.1 review feedback: show the instruction being typed rather than an instant paste.
            shell.TypeCommandGradually(northstarCommand);
            Mark("instruction-typed");
            await Hold(4);
        }

        string traceText;
        string traceId;
        bool usedModel;
        if (string.Equals(scenario, "TrackB", StringComparison.OrdinalIgnoreCase))
        {
            shell.SetClassification("PUBLIC");
            shell.SetPlanningMode(llmAssisted: true);
            shell.SetCloudConsent(true);
            shell.SetCommand(vegaCommand);
            Mark("track-b-configured");
        }
        else if (!isV151)
        {
            shell.EnsureRestrictedClassification();
            shell.SetPlanningMode(llmAssisted: false);
            shell.SetCloudConsent(false);
            shell.SetCommand(northstarCommand);
            Mark("track-a-configured");
        }

        await Hold(5);
        shell.ClickRun();
        Mark("run-click");
        Mark("workflow-started");
        var status = shell.WaitForStatus(
            text => text.Contains("Workflow succeeded", StringComparison.Ordinal) || IsTerminalFailure(text),
            ShellWindowSession.WorkflowTimeout,
            "captured workflow result");
        Assert.True(status.Contains("Workflow succeeded", StringComparison.Ordinal), "The captured scenario failed: " + status);
        traceId = ExtractTraceId(status);
        var summary = shell.WaitForSummary(text => text.Contains("Private summary", StringComparison.Ordinal), ShellWindowSession.SummaryTimeout, "private summary");
        Assert.Contains("Private summary", summary, StringComparison.Ordinal);
        traceText = shell.ReadTrace();
        usedModel = traceText.Contains("deterministic-grammar, usedModel=false", StringComparison.Ordinal) ? false
            : traceText.Contains("cloud-plan, usedModel=true", StringComparison.Ordinal) ? true
            : throw new Xunit.Sdk.XunitException("The captured trace does not expose truthful planner provenance: " + traceText);
        if (string.Equals(scenario, "TrackB", StringComparison.OrdinalIgnoreCase))
        {
            Assert.True(usedModel, "Track B capture did not use the LLM-assisted planner.");
            Assert.Contains("cloud-plan", traceText, StringComparison.Ordinal);
        }
        else
        {
            Assert.False(usedModel, "Track A capture must not claim model output.");
            Assert.Contains("deterministic-grammar", traceText, StringComparison.Ordinal);
        }

        Mark("workflow-succeeded", "planner=" + (usedModel ? "cloud-plan" : "deterministic-grammar"));
        await Hold(10);

        using var automation = new FlaUI.UIA3.UIA3Automation();
        if (isV151)
        {
            // Reviewer feedback: the full Shell covered the subordinate windows. Minimize the
            // command surface and let the broker place all three independent windows in the
            // full work area before the ticker scene, so every context change is visible.
            await using var operatorClient = await broker.CreateOperatorClientAsync();
            // With the command surface minimized, side-by-side uses the full work area and gives
            // every WPF/WebView2 window equal, unobstructed space for the ticker changes.
            var layout = await operatorClient.ArrangeWindowsAsync("side-by-side", traceId);
            Assert.True(layout.Applied,
                "The v1.5.1 side-by-side layout was not applied: " + layout.DenialCode + " " + layout.DenialMessage);
            shell.MinimizeMainWindow();
            Mark("demo-layout", "shell minimized; side-by-side applied");
            await Hold(6);
        }
        else
        {
            shell.ClickDemoLayout();
            Mark("demo-layout");
            await Hold(6);
        }

        var windows = isV151
            ? WaitForV151Windows(automation, TimeSpan.FromSeconds(40))
            : WaitForSampleWindows(automation, TimeSpan.FromSeconds(30));
        var sampleProcesses = Process.GetProcessesByName("Aether.SampleApps")
            .Where(process => !process.HasExited)
            .ToArray();
        var webView2Processes = Process.GetProcessesByName("Aether.SampleApps.WebView2")
            .Where(process => !process.HasExited)
            .ToArray();
        var allPids = sampleProcesses.Select(process => process.Id)
            .Concat(webView2Processes.Select(process => process.Id))
            .ToArray();
        if (isV151)
        {
            Assert.Equal(3, windows.Count);
            Assert.All(windows.Values, window =>
            {
                var bounds = window.BoundingRectangle;
                Assert.True(bounds.Width > 300, $"Demo window '{window.Title}' is too narrow: {bounds.Width}px.");
                Assert.True(bounds.Height > 200, $"Demo window '{window.Title}' is too short: {bounds.Height}px.");
                Assert.False(window.IsOffscreen, $"Demo window '{window.Title}' is off-screen.");
            });
        }

        Mark("sample-windows", string.Join(",", windows.Keys) + (isV151 ? ",webview2" : ""));
        await Hold(8);

        foreach (var ticker in new[] { "VEGA", "ORIN" })
        {
            SelectWatchlistTicker(windows["watchlist"], ticker);
            Mark("ticker-" + ticker.ToLowerInvariant());
            await Hold(10);
        }

        if (!isV151)
        {
            shell.SelectTraceTab();
            Mark("inspector");
            await Hold(10);
        }

        Mark("ticker-scene-complete");
        await Hold(6);

        var completed = DateTimeOffset.UtcNow;
        var manifest = new
        {
            schemaVersion = "1.0",
            kind = "windows11-demo-capture",
            scenario,
            startedAtUtc = started,
            completedAtUtc = completed,
            commitSha = Environment.GetEnvironmentVariable("AETHER_DEMO_SHA") ?? string.Empty,
            runId = Environment.GetEnvironmentVariable("AETHER_DEMO_RUN_ID") ?? string.Empty,
            traceId,
            planner = usedModel ? "cloud-plan" : "deterministic-grammar",
            usedModel,
            pids = allPids,
            tickers = new[] { "VEGA", "ORIN" },
            webView2 = isV151,
            events,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(eventsPath))!);
        File.WriteAllText(eventsPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        Mark("manifest-written");
    }

    private const string LiveShortInstruction =
        "Open Vega analytics with Watchlist, Risk Monitor and WebView2 Chart. Arrange and synchronize all three applications.";

    /// <summary>
    /// 25-second live-LLM short-demo capture. It is intentionally a DemoCapture scenario (never CI):
    /// it requires a real configured PUBLIC cloud/local provider and fails if the planner falls back
    /// to deterministic grammar, selects the legacy WPF chart, or the WebView2 bridge does not ack.
    /// </summary>
    private async Task CaptureLiveShortDemoAsync(string eventsPath)
    {
        var started = DateTimeOffset.UtcNow;
        var holdScale = double.TryParse(Environment.GetEnvironmentVariable("AETHER_DEMO_HOLD_SCALE"), out var configuredScale)
            ? Math.Clamp(configuredScale, 0.2, 3.0)
            : 1.0;
        Task Hold(double seconds) => Task.Delay(TimeSpan.FromSeconds(seconds * holdScale), CancellationToken.None);
        var events = new List<object>();
        void Mark(string name, string? detail = null) =>
            events.Add(new { name, timestampUtc = DateTimeOffset.UtcNow, detail });

        var samplesExecutable = DesktopExecutableLocator.ResolveWpfSampleApps();
        var webView2Executable = DesktopExecutableLocator.ResolveWebView2Chart();
        await using var broker = await NamedPipeBrokerHarness.StartAsync(
            "demo-capture-liveshort",
            useWindowsRegistry: true,
            wpfSamplesExe: samplesExecutable,
            webView2ChartExe: webView2Executable);
        using var shell = ShellWindowSession.Launch(broker.EndpointFile, emptyInstruction: true);

        _ = shell.WaitForBackendModeContaining("named-pipe", ShellWindowSession.BackendTimeout);
        shell.WaitForStatus(text => text.Contains("Registered", StringComparison.Ordinal), ShellWindowSession.RegistrationTimeout, "shell registration");
        shell.WaitForAppsObservation(
            text => text.Contains("Broker state observed", StringComparison.Ordinal),
            ShellWindowSession.ElementTimeout,
            "initial broker runtime observation");
        await using var operatorClient = await broker.CreateOperatorClientAsync();

        // Preset selects Watchlist, Risk and the WebView2 chart in Strict scope; then enable PUBLIC
        // synthetic data, explicit consent and the live planner AFTER the preset (the preset resets
        // the planner to deterministic for its own reference demo).
        shell.ClickWebView2DemoPreset();
        shell.SetClassification("PUBLIC");
        shell.SetPlanningMode(llmAssisted: true);
        shell.SetCloudConsent(true);
        // Preset fills the reference instruction; clear it so the short opens on an empty field and
        // the typed instruction is visibly composed from scratch.
        shell.SetCommand(string.Empty);
        Mark("shell-ready");
        await Hold(2);

        Mark("typing-started");
        shell.TypeCommandGradually(LiveShortInstruction);
        Mark("instruction-typed");
        await Hold(1.5);

        shell.ClickRun();
        Mark("run-click");
        Mark("workflow-started");
        var status = shell.WaitForStatus(
            text => text.Contains("Workflow succeeded", StringComparison.Ordinal) || IsTerminalFailure(text),
            ShellWindowSession.WorkflowTimeout,
            "live short workflow result");
        Assert.True(
            status.Contains("Workflow succeeded", StringComparison.Ordinal),
            "The live short workflow failed (a live provider failure is not a pass):" + Environment.NewLine + status);
        var traceId = ExtractTraceId(status);
        Mark("workflow-succeeded");
        await Hold(1);

        // FIX-01/T09: wait for the Shell's authoritative broker refresh and verify both views
        // converge to the same three HEALTHY PIDs; a STOPPED/live-PID contradiction fails the take.
        shell.WaitForAppsObservation(
            text => text.Contains("healthy 3/4", StringComparison.Ordinal),
            TimeSpan.FromSeconds(15),
            "three selected apps healthy in Applications after live workflow");
        Mark("apps-healthy");
        var health = await operatorClient.HealthProbeAsync();
        var selection = new[] { "sample.watchlist", "sample.risk", "sample.chart.webview2" };
        foreach (var appId in selection)
        {
            var runtime = health.AppRuntime.Single(item => item.AppId == appId);
            Assert.Equal(AppRuntimeState.Healthy, runtime.State);
            Assert.True(runtime.CurrentProcessId > 0, appId + " must expose a current PID");
            Assert.True(runtime.Registered, appId + " must be registered");
        }

        Assert.Equal(AppRuntimeState.Stopped, health.AppRuntime.Single(item => item.AppId == "sample.chart").State);
        var firstRuntimePids = selection.ToDictionary(
            appId => appId,
            appId => health.AppRuntime.Single(item => item.AppId == appId).CurrentProcessId);
        Assert.Equal(3, firstRuntimePids.Values.Distinct().Count());
        var appsObservation = shell.ReadAppsObservation();
        var processesBeforeLayout = shell.ReadProcesses();
        // UIA can briefly expose a partial DataGrid row set right after the projection refresh; retry
        // until every authoritative PID and both health states are visible in Applications.
        var gridDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(8);
        var appsGridText = shell.ReadAppsGridText();
        while (DateTime.UtcNow < gridDeadline
               && (!firstRuntimePids.Values.All(pid => appsGridText.Contains(pid.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
                   || !appsGridText.Contains("HEALTHY", StringComparison.Ordinal)
                   || !appsGridText.Contains("STOPPED", StringComparison.Ordinal)))
        {
            await Task.Delay(200);
            appsGridText = shell.ReadAppsGridText();
        }
        foreach (var appId in selection)
        {
            Assert.Contains($"{appId}  status=HEALTHY  pid={firstRuntimePids[appId]}", processesBeforeLayout, StringComparison.Ordinal);
            Assert.DoesNotContain($"{appId}  status=STOPPED", processesBeforeLayout, StringComparison.Ordinal);
        }

        Assert.Contains("sample.chart  status=STOPPED  pid=n/a", processesBeforeLayout, StringComparison.Ordinal);
        Assert.Contains("HEALTHY", appsGridText, StringComparison.Ordinal);
        Assert.Contains("STOPPED", appsGridText, StringComparison.Ordinal);
        foreach (var pid in firstRuntimePids.Values)
        {
            Assert.Contains(pid.ToString(System.Globalization.CultureInfo.InvariantCulture), appsGridText, StringComparison.Ordinal);
            Assert.Contains(pid.ToString(System.Globalization.CultureInfo.InvariantCulture), processesBeforeLayout, StringComparison.Ordinal);
        }

        var planPreview = shell.ReadPlanPreview();
        Assert.Contains("planner=cloud-plan", planPreview, StringComparison.Ordinal);
        Assert.Contains("usedModel=true", planPreview, StringComparison.Ordinal);
        Assert.Contains("validation=PASS", planPreview, StringComparison.Ordinal);
        Assert.Contains("authorization=PASS", planPreview, StringComparison.Ordinal);
        Assert.Contains("execution=success", planPreview, StringComparison.Ordinal);
        Assert.Contains("providerModel=openai/gpt-4o-mini", planPreview, StringComparison.Ordinal);
        Assert.Contains("app=sample.chart.webview2", planPreview, StringComparison.Ordinal);
        Assert.DoesNotContain("app=sample.chart\n", planPreview, StringComparison.Ordinal);
        Assert.DoesNotContain("usedModel=false", planPreview, StringComparison.Ordinal);
        Mark("plan-preview");
        await Hold(4);

        // FIX-03/T09: the recorded stage timeline must prove validation + whole-plan authorization
        // happened before the first execution stage; no fabricated ordering.
        var timelineText = shell.ReadTimeline();
        var stageRows = timelineText.Split(Environment.NewLine)
            .Select(line => StageTimelineFormatter.TryParseEventLine(line, out var row) ? row : null)
            .Where(row => row is not null)
            .Select(row => row!)
            .ToArray();
        Assert.NotEmpty(stageRows);
        int StageIndex(string stage, string outcome) => Array.FindIndex(stageRows, row => row.Stage == stage && row.Outcome == outcome);
        var validatingStarted = StageIndex("VALIDATING", "STARTED");
        var validatingSucceeded = StageIndex("VALIDATING", "SUCCEEDED");
        var authorizingStarted = StageIndex("AUTHORIZING", "STARTED");
        var authorizingSucceeded = StageIndex("AUTHORIZING", "SUCCEEDED");
        var executingStarted = StageIndex("EXECUTING", "STARTED");
        var completedSucceeded = StageIndex("COMPLETED", "SUCCEEDED");
        Assert.True(validatingStarted >= 0, timelineText);
        Assert.True(validatingStarted < validatingSucceeded, timelineText);
        Assert.True(validatingSucceeded < authorizingStarted, timelineText);
        Assert.True(authorizingStarted < authorizingSucceeded, timelineText);
        Assert.True(authorizingSucceeded < executingStarted, timelineText);
        Assert.True(executingStarted < completedSucceeded, timelineText);
        var planningSucceeded = StageIndex("PLANNING", "SUCCEEDED");
        Assert.True(planningSucceeded >= 0, timelineText);
        Assert.All(stageRows.Skip(planningSucceeded), row =>
        {
            Assert.NotEqual("-", row.PlanId);
            Assert.Equal("cloud-plan", row.Planner);
            Assert.Equal("true", row.UsedModel);
            Assert.Equal("openai/gpt-4o-mini", row.Model);
        });
        Assert.All(stageRows.Take(planningSucceeded), row =>
        {
            Assert.Equal("-", row.PlanId);
            Assert.True(row.Planner is "-" or "cloud-plan", row.Planner);
            Assert.True(row.UsedModel is "-" or "false" or "true", row.UsedModel);
        });
        Assert.Contains("run=run-", timelineText, StringComparison.Ordinal);
        var stageRunId = Regex.Match(timelineText, @"run=(run-[0-9a-f]+)", RegexOptions.CultureInvariant).Groups[1].Value;
        Assert.NotEmpty(stageRunId);
        Mark("stage-timeline", stageRunId);
        await Hold(2);

        var layout = await operatorClient.ArrangeWindowsAsync("side-by-side", traceId);
        Assert.True(layout.Applied, "The live demo layout was not applied: " + layout.DenialCode + " " + layout.DenialMessage);
        shell.MinimizeMainWindow();
        Mark("demo-layout");
        await Hold(1);

        using var automation = new FlaUI.UIA3.UIA3Automation();
        var windows = WaitForV151Windows(automation, TimeSpan.FromSeconds(40));
        Assert.Equal(3, windows.Count);
        Mark("apps-visible");
        await Hold(4.5);

        SelectWatchlistTicker(windows["watchlist"], "VEGA");
        Mark("ticker-vega");
        await Hold(1.5);
        SelectWatchlistTicker(windows["watchlist"], "ORIN");
        WaitForWindowText(windows["risk"], "RiskSelectedInstrument", text => text.Contains("ORIN", StringComparison.Ordinal), TimeSpan.FromSeconds(20));
        WaitForWindowText(
            windows["webview2"],
            "WebView2BridgeStatus",
            text => text.Contains("ack ORIN", StringComparison.Ordinal) && text.Contains("JS points", StringComparison.Ordinal),
            TimeSpan.FromSeconds(25));
        Mark("ticker-orin", "risk=ORIN; webview2=ack ORIN");
        await Hold(4.5);

        shell.RestoreMainWindow();
        shell.SelectResultTab("Processes");
        var processesText = shell.ReadProcesses();
        var postSyncHealth = await operatorClient.HealthProbeAsync();
        foreach (var appId in selection)
        {
            Assert.Contains($"{appId}  status=HEALTHY  pid={firstRuntimePids[appId]}", processesText, StringComparison.Ordinal);
            Assert.DoesNotContain($"{appId}  status=STOPPED", processesText, StringComparison.Ordinal);
        }

        Mark("processes");
        await Hold(3.5);
        shell.SelectResultTab("Inspector");
        Mark("inspector");
        await Hold(2.5);
        shell.SelectResultTab("Trace / audit");
        Mark("trace");
        await Hold(2);

        var traceText = shell.ReadTrace();
        int[] AppPids() => Process.GetProcessesByName("Aether.SampleApps").Where(process => !process.HasExited).Select(process => process.Id)
            .Concat(Process.GetProcessesByName("Aether.SampleApps.WebView2").Where(process => !process.HasExited).Select(process => process.Id))
            .OrderBy(pid => pid).ToArray();
        var firstRunPids = AppPids();

        // Repeat execution gate (AC-03): a second live workflow must reuse the healthy host processes
        // instead of spawning duplicates. The final short edit ignores this extra raw segment; the
        // evidence records the two traces and the unchanged PID set.
        Mark("repeat-started");
        shell.ClickRun();
        var repeatStatus = shell.WaitForStatus(
            text => (text.Contains("Workflow succeeded", StringComparison.Ordinal) || IsTerminalFailure(text))
                    && (text.Contains("Trace ", StringComparison.Ordinal) && !text.Contains(traceId, StringComparison.Ordinal)),
            ShellWindowSession.WorkflowTimeout,
            "repeat live short workflow result");
        Assert.True(
            repeatStatus.Contains("Workflow succeeded", StringComparison.Ordinal),
            "The repeat live short workflow failed:" + Environment.NewLine + repeatStatus);
        var repeatTraceId = ExtractTraceId(repeatStatus);
        var repeatPlanPreview = shell.ReadPlanPreview();
        Assert.Contains("planner=cloud-plan", repeatPlanPreview, StringComparison.Ordinal);
        Assert.Contains("usedModel=true", repeatPlanPreview, StringComparison.Ordinal);
        Assert.Contains("app=sample.chart.webview2", repeatPlanPreview, StringComparison.Ordinal);
        shell.WaitForAppsObservation(
            text => text.Contains("healthy 3/4", StringComparison.Ordinal),
            TimeSpan.FromSeconds(15),
            "three selected apps healthy after repeat live run");
        var afterRepeatHealth = await operatorClient.HealthProbeAsync();
        var afterRepeatPids = selection.Select(appId => afterRepeatHealth.AppRuntime.Single(item => item.AppId == appId).CurrentProcessId).ToArray();
        Assert.Equal(firstRuntimePids.Values.OrderBy(pid => pid), afterRepeatPids.OrderBy(pid => pid));
        Assert.Equal(firstRunPids, AppPids());
        var repeatPlanId = Regex.Match(repeatPlanPreview, @"(?:^|\n)plan=([^\s]+)", RegexOptions.CultureInvariant).Groups[1].Value;
        Mark("repeat-succeeded", "pids-unchanged=" + string.Join(",", afterRepeatPids));
        await Hold(2);
        Mark("capture-complete");
        await Hold(1);

        var allPids = afterRepeatPids.OrderBy(pid => pid).ToArray();
        var planId = Regex.Match(planPreview, @"(?:^|\n)plan=([^\s]+)", RegexOptions.CultureInvariant).Groups[1].Value;
        var providerModel = Regex.Match(planPreview, @"providerModel=([^\s]+)", RegexOptions.CultureInvariant).Groups[1].Value;
        var provider = providerModel.Split('/', 2)[0];
        var model = providerModel.Contains('/', StringComparison.Ordinal) ? providerModel.Split('/', 2)[1] : providerModel;
        var egressMatch = Regex.Match(traceText, @"attempts=(\d+) succeeded=(\d+) denied=(\d+)", RegexOptions.CultureInvariant);
        var selectedApps = new[] { "sample.watchlist", "sample.risk", "sample.chart.webview2" };

        var manifest = new
        {
            schemaVersion = "1.0",
            kind = "windows11-demo-capture",
            scenario = "LiveShort25",
            startedAtUtc = started,
            completedAtUtc = DateTimeOffset.UtcNow,
            commitSha = Environment.GetEnvironmentVariable("AETHER_DEMO_SHA") ?? string.Empty,
            runId = Environment.GetEnvironmentVariable("AETHER_DEMO_RUN_ID") ?? string.Empty,
            traceId,
            planId,
            planner = "cloud-plan",
            provider,
            model,
            usedModel = true,
            classification = "PUBLIC",
            cloudConsent = true,
            selectedApps,
            authorizationOutcome = "validated-and-authorized",
            egressAttempts = egressMatch.Success ? int.Parse(egressMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1,
            egressSucceeded = egressMatch.Success ? int.Parse(egressMatch.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) : -1,
            egressDenied = egressMatch.Success ? int.Parse(egressMatch.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) : -1,
            tickers = new[] { "VEGA", "ORIN" },
            tickerTransitions = new[] { "VEGA->ORIN" },
            renderAcknowledgements = new[] { "WebView2 ack ORIN" },
            pids = allPids,
            webView2 = true,
            instruction = LiveShortInstruction,
            planPreview,
            stageRunId,
            stageTimeline = timelineText,
            stageEventCount = stageRows.Length,
            appsObservation,
            appsGridText,
            processesText,
            runtimeStates = postSyncHealth.AppRuntime.Select(item => new
            {
                appId = item.AppId,
                state = item.State.ToString().ToUpperInvariant(),
                currentPid = item.CurrentProcessId,
                lastPid = item.LastProcessId,
                registered = item.Registered,
                instanceId = item.InstanceId,
                reason = item.StateReason,
                observedUnixMs = item.ObservedUnixMs,
            }).ToArray(),
            repeat = new
            {
                traceId = repeatTraceId,
                planId = repeatPlanId,
                planner = "cloud-plan",
                usedModel = true,
                // Compare sorted PID sets: afterRepeatPids is in selection order while AppPids is
                // sorted numerically, so a raw sequence comparison would report a false negative.
                pidsBefore = firstRunPids.OrderBy(pid => pid).ToArray(),
                pidsAfter = afterRepeatPids.OrderBy(pid => pid).ToArray(),
                samePids = firstRunPids.OrderBy(pid => pid).SequenceEqual(afterRepeatPids.OrderBy(pid => pid)),
                planPreview = repeatPlanPreview,
                runtimePids = afterRepeatPids.OrderBy(pid => pid).ToArray(),
            },
            events,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(eventsPath))!);
        File.WriteAllText(eventsPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string WaitForWindowText(
        FlaUI.Core.AutomationElements.Window window,
        string automationId,
        Func<string, bool> predicate,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        var last = string.Empty;
        while (DateTime.UtcNow < deadline)
        {
            var element = window.FindFirstDescendant(criteria => criteria.ByAutomationId(automationId));
            last = element?.Name ?? string.Empty;
            if (predicate(last))
            {
                return last;
            }

            Thread.Sleep(250);
        }

        throw new Xunit.Sdk.XunitException($"Window text '{automationId}' did not satisfy the predicate within {timeout.TotalSeconds:0}s; last='{last}'.");
    }

    private static Dictionary<string, FlaUI.Core.AutomationElements.Window> WaitForSampleWindows(
        FlaUI.UIA3.UIA3Automation automation,
        TimeSpan timeout)
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["watchlist"] = "Synthetic Watchlist",
            ["risk"] = "Synthetic Risk View",
            ["chart"] = "Synthetic Bond Chart",
        };
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var found = new Dictionary<string, FlaUI.Core.AutomationElements.Window>(StringComparer.Ordinal);
            foreach (var process in Process.GetProcessesByName("Aether.SampleApps").Where(process => !process.HasExited))
            {
                var windows = FlaUI.Core.Application.Attach(process.Id).GetAllTopLevelWindows(automation);
                foreach (var (key, title) in titles)
                {
                    var window = windows.FirstOrDefault(candidate => candidate.Title.Contains(title, StringComparison.Ordinal));
                    if (window is not null)
                    {
                        found[key] = window;
                    }
                }
            }

            if (found.Count == titles.Count)
            {
                return found;
            }

            Thread.Sleep(250);
        }

        throw new Xunit.Sdk.XunitException("The real WPF sample windows did not appear for the demo capture scenario.");
    }

    private static Dictionary<string, FlaUI.Core.AutomationElements.Window> WaitForV151Windows(
        FlaUI.UIA3.UIA3Automation automation,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var found = new Dictionary<string, FlaUI.Core.AutomationElements.Window>(StringComparer.Ordinal);
            foreach (var process in Process.GetProcessesByName("Aether.SampleApps").Where(process => !process.HasExited))
            {
                var windows = FlaUI.Core.Application.Attach(process.Id).GetAllTopLevelWindows(automation);
                foreach (var (key, title) in new[] { ("watchlist", "Synthetic Watchlist"), ("risk", "Synthetic Risk View") })
                {
                    var window = windows.FirstOrDefault(candidate => candidate.Title.Contains(title, StringComparison.Ordinal));
                    if (window is not null)
                    {
                        found[key] = window;
                    }
                }
            }

            foreach (var process in Process.GetProcessesByName("Aether.SampleApps.WebView2").Where(process => !process.HasExited))
            {
                var windows = FlaUI.Core.Application.Attach(process.Id).GetAllTopLevelWindows(automation);
                var window = windows.FirstOrDefault(candidate => candidate.Title.Contains("Synthetic Bond Chart (WebView2)", StringComparison.Ordinal));
                if (window is not null)
                {
                    found["webview2"] = window;
                }
            }

            if (found.Count == 3)
            {
                return found;
            }

            Thread.Sleep(250);
        }

        throw new Xunit.Sdk.XunitException("The v1.5.1 demo windows (WPF watchlist/risk + WebView2 chart) did not appear.");
    }

    private static void SelectWatchlistTicker(FlaUI.Core.AutomationElements.Window watchlist, string ticker)
    {
        var grid = watchlist.FindFirstDescendant(criteria => criteria.ByAutomationId("WatchlistGrid"))?.AsDataGridView()
            ?? throw new Xunit.Sdk.XunitException("WatchlistGrid was not found in the demo capture scenario.");
        var row = grid.Rows.FirstOrDefault(candidate =>
            candidate.Cells.Any(cell => string.Equals(cell.Value?.ToString(), ticker, StringComparison.Ordinal)))
            ?? throw new Xunit.Sdk.XunitException($"Watchlist row '{ticker}' was not found in the demo capture scenario.");
        var selection = row.Patterns.SelectionItem.PatternOrDefault
            ?? throw new Xunit.Sdk.XunitException($"Watchlist row '{ticker}' does not expose SelectionItem.");
        selection.Select();
    }
}
