using Aether.Contracts.V1;

namespace Aether.Shell.Core;

/// <summary>
/// Pure mapping from the broker's authoritative snapshot + runtime health to the Shell's app view.
/// Missing/stale/contradictory data is never promoted to a healthy or stopped claim.
/// </summary>
public static class AppRuntimeProjector
{
    public static RuntimeProjection Project(
        SnapshotReply snapshot,
        HealthProbeReply health,
        DateTimeOffset now,
        TimeSpan staleAfter,
        IReadOnlyDictionary<string, int>? lastExecutionPids = null,
        IReadOnlyDictionary<string, int>? previousLastPids = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(health);
        lastExecutionPids ??= new Dictionary<string, int>(StringComparer.Ordinal);
        previousLastPids ??= new Dictionary<string, int>(StringComparer.Ordinal);

        var observedAt = health.ObservedUnixMs > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(health.ObservedUnixMs)
            : now;
        var projectionStale = health.ObservedUnixMs <= 0
            || now - observedAt > staleAfter
            || (health.AppRuntime.Count == 0 && health.ObservedUnixMs <= 0);
        var runtimeByApp = health.AppRuntime
            .GroupBy(item => item.AppId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var catalog = snapshot.Apps
            .Where(app => app.Launchable)
            .OrderBy(app => app.DisplayName, StringComparer.Ordinal)
            .ToArray();
        var apps = new List<AppRuntimeView>(catalog.Length);

        foreach (var app in catalog)
        {
            runtimeByApp.TryGetValue(app.AppId, out var runtime);
            lastExecutionPids.TryGetValue(app.AppId, out var lastExecutionPid);
            previousLastPids.TryGetValue(app.AppId, out var previousPid);
            var observed = runtime is not null && runtime.ObservedUnixMs > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(runtime.ObservedUnixMs)
                : observedAt;
            var age = now - observed;
            var isStale = projectionStale || runtime is null || runtime.ObservedUnixMs <= 0 || age > staleAfter;
            var state = MapState(runtime?.State ?? AppRuntimeState.Unknown);
            var instanceId = string.IsNullOrWhiteSpace(runtime?.InstanceId) ? null : runtime.InstanceId;
            var currentPid = runtime?.CurrentProcessId ?? 0;
            var lastPid = runtime?.LastProcessId ?? 0;
            var registered = runtime?.Registered ?? false;
            var reason = runtime?.StateReason;
            var isValidPid = currentPid > 0;

            if (isStale)
            {
                var historical = isValidPid ? currentPid : lastPid > 0 ? lastPid : previousPid;
                apps.Add(new AppRuntimeView(
                    app.AppId,
                    app.DisplayName,
                    app.Launchable,
                    RuntimeDisplayState.Stale,
                    "STALE",
                    instanceId,
                    CurrentPid: 0,
                    LastPid: historical,
                    lastExecutionPid > 0 ? lastExecutionPid : null,
                    Registered: false,
                    "broker observation unavailable or stale",
                    observed,
                    age,
                    IsStale: true));
                continue;
            }

            // Never promote a contradictory payload: healthy requires registration and a live PID.
            if (state is RuntimeDisplayState.Healthy && (!registered || !isValidPid))
            {
                state = RuntimeDisplayState.Unknown;
                currentPid = 0;
                reason = "health reported healthy without confirmed registration/PID";
            }
            else if (state is RuntimeDisplayState.Unresponsive && !isValidPid)
            {
                state = RuntimeDisplayState.Unknown;
                reason = "unresponsive state without a verified current PID";
            }
            else if (state is RuntimeDisplayState.Starting && registered && isValidPid)
            {
                // Pending confirmation: never call it healthy before the broker does.
                state = RuntimeDisplayState.Starting;
            }
            else if (state is RuntimeDisplayState.Exited or RuntimeDisplayState.Stopped)
            {
                // Current PID cannot be live for stopped/exited processes. Prefer the broker's
                // explicitly historical last PID; only fall back to the contradictory current PID
                // as historical when no last PID was supplied.
                if (isValidPid && lastPid <= 0)
                {
                    lastPid = currentPid;
                }
                currentPid = 0;
                registered = false;
            }

            var status = state switch
            {
                RuntimeDisplayState.Healthy => "HEALTHY",
                RuntimeDisplayState.Starting => "STARTING",
                RuntimeDisplayState.Unresponsive => "UNRESPONSIVE",
                RuntimeDisplayState.Exited => "EXITED",
                RuntimeDisplayState.Stopped => "STOPPED",
                _ => "UNKNOWN",
            };
            apps.Add(new AppRuntimeView(
                app.AppId,
                app.DisplayName,
                app.Launchable,
                state,
                status,
                instanceId,
                currentPid,
                lastPid,
                lastExecutionPid > 0 ? lastExecutionPid : null,
                registered,
                reason,
                observed,
                age,
                IsStale: false));
        }

        return new RuntimeProjection(apps, observedAt, projectionStale, projectionStale ? "broker observation missing or stale" : null);
    }

    private static RuntimeDisplayState MapState(AppRuntimeState state) => state switch
    {
        AppRuntimeState.Starting => RuntimeDisplayState.Starting,
        AppRuntimeState.Healthy => RuntimeDisplayState.Healthy,
        AppRuntimeState.Unresponsive => RuntimeDisplayState.Unresponsive,
        AppRuntimeState.Exited => RuntimeDisplayState.Exited,
        AppRuntimeState.Stopped => RuntimeDisplayState.Stopped,
        _ => RuntimeDisplayState.Unknown,
    };
}
