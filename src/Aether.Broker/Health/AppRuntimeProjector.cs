using Aether.Broker.Launching;
using Aether.Broker.Registry;
using Aether.Broker.Sessions;
using Aether.Contracts.V1;

namespace Aether.Broker.Health;

/// <summary>
/// Projects the broker's authoritative launch, registration and health bookkeeping into a single
/// per-app current-state view. A PID is only reported as current while a live process and (for
/// healthy/unresponsive) an active registration are confirmed; exited/stopped entries carry no
/// current PID. Historical PIDs are exposed separately and must never be rendered as live.
/// </summary>
public sealed class AppRuntimeProjector
{
    private readonly AppRegistry _registry;
    private readonly SessionManager _sessions;
    private readonly AppLauncher _launcher;
    private readonly HealthMonitor _health;
    private readonly TimeProvider _timeProvider;

    public AppRuntimeProjector(
        AppRegistry registry,
        SessionManager sessions,
        AppLauncher launcher,
        HealthMonitor health,
        TimeProvider? timeProvider = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        _health = health ?? throw new ArgumentNullException(nameof(health));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public IReadOnlyList<AppRuntimeSnapshot> Project()
    {
        var now = _timeProvider.GetUtcNow();
        var observedMs = now.ToUnixTimeMilliseconds();
        var sessions = _sessions.SnapshotSessions();
        var launched = _launcher.Snapshot();
        var healthByInstance = _health.Evaluate()
            .GroupBy(report => report.InstanceId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var result = new List<AppRuntimeSnapshot>();

        foreach (var app in _registry.Ordered)
        {
            var session = sessions
                .Where(candidate => string.Equals(candidate.AppId, app.AppId, StringComparison.Ordinal))
                .OrderByDescending(candidate => candidate.CreatedAtUtc)
                .FirstOrDefault();
            var launch = launched
                .Where(candidate => string.Equals(candidate.AppId, app.AppId, StringComparison.Ordinal))
                .OrderByDescending(candidate => candidate.LaunchedAtUtc)
                .FirstOrDefault();
            var snapshot = new AppRuntimeSnapshot
            {
                AppId = app.AppId,
                DisplayName = app.DisplayName,
                Launchable = app.Launchable,
                ObservedUnixMs = observedMs,
                State = AppRuntimeState.Unknown,
            };

            if (session is not null)
            {
                healthByInstance.TryGetValue(session.InstanceId, out var report);
                var launchExited = launch is not null
                    && string.Equals(launch.InstanceId, session.InstanceId, StringComparison.Ordinal)
                    && launch.HasExited;
                if (report?.State == AppHealthState.Exited || launchExited)
                {
                    snapshot.State = AppRuntimeState.Exited;
                    snapshot.InstanceId = session.InstanceId;
                    snapshot.LastProcessId = session.ProcessId;
                    snapshot.Registered = false;
                    snapshot.StateReason = "process exited";
                }
                else if (report?.State == AppHealthState.Unresponsive)
                {
                    snapshot.State = AppRuntimeState.Unresponsive;
                    snapshot.InstanceId = session.InstanceId;
                    snapshot.CurrentProcessId = session.ProcessId;
                    snapshot.Registered = true;
                    snapshot.StateReason = "heartbeat missed";
                }
                else if (report?.State == AppHealthState.Healthy)
                {
                    snapshot.State = AppRuntimeState.Healthy;
                    snapshot.InstanceId = session.InstanceId;
                    snapshot.CurrentProcessId = session.ProcessId;
                    snapshot.Registered = true;
                    snapshot.StateReason = "registration and health confirmed";
                }
                else
                {
                    snapshot.State = AppRuntimeState.Unknown;
                    snapshot.InstanceId = session.InstanceId;
                    snapshot.CurrentProcessId = session.ProcessId;
                    snapshot.Registered = true;
                    snapshot.StateReason = "health unavailable";
                }
            }
            else if (launch is not null)
            {
                snapshot.InstanceId = launch.InstanceId;
                if (launch.HasExited)
                {
                    snapshot.State = AppRuntimeState.Exited;
                    snapshot.LastProcessId = launch.ProcessId;
                    snapshot.Registered = false;
                    snapshot.StateReason = "process exited before registration";
                }
                else
                {
                    // Launch accepted and a process exists, but no session/registration yet. This is
                    // pending, never healthy and never stopped.
                    snapshot.State = AppRuntimeState.Starting;
                    snapshot.CurrentProcessId = launch.ProcessId;
                    snapshot.Registered = false;
                    snapshot.StateReason = "launch accepted; awaiting registration";
                }
            }
            else
            {
                snapshot.State = AppRuntimeState.Stopped;
                snapshot.StateReason = "no live process";
            }

            result.Add(snapshot);
        }

        return result;
    }
}
