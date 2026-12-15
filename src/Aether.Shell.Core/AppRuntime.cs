using System.Globalization;
using Aether.Contracts.V1;

namespace Aether.Shell.Core;

/// <summary>Presentation-level runtime state. Stale/Unknown never claims healthy or stopped.</summary>
public enum RuntimeDisplayState
{
    Unknown = 0,
    Starting = 1,
    Healthy = 2,
    Unresponsive = 3,
    Exited = 4,
    Stopped = 5,
    Stale = 6,
}

/// <summary>One app's current runtime view from the authoritative broker projection.</summary>
public sealed record AppRuntimeView(
    string AppId,
    string DisplayName,
    bool Launchable,
    RuntimeDisplayState State,
    string StatusText,
    string? InstanceId,
    int CurrentPid,
    int LastPid,
    int? LastExecutionPid,
    bool Registered,
    string? Reason,
    DateTimeOffset ObservedAtUtc,
    TimeSpan Age,
    bool IsStale)
{
    public bool HasCurrentPid => CurrentPid > 0;

    /// <summary>Current PID only when a live process is verified; historical PIDs are labelled.</summary>
    public string PidText => CurrentPid > 0
        ? CurrentPid.ToString(CultureInfo.InvariantCulture)
        : LastPid > 0
            ? "last " + LastPid.ToString(CultureInfo.InvariantCulture)
            : LastExecutionPid is > 0
                ? "last-run " + LastExecutionPid.Value.ToString(CultureInfo.InvariantCulture)
                : "—";

    public string FreshnessText => IsStale
        ? FormattableString.Invariant($"stale ({Age.TotalSeconds:0.0}s old)")
        : FormattableString.Invariant($"{Age.TotalSeconds:0.0}s ago");

    public bool Matches(int processId) => CurrentPid > 0 && CurrentPid == processId;
}

/// <summary>A consistent snapshot of all apps plus observation metadata used by both UI views.</summary>
public sealed record RuntimeProjection(
    IReadOnlyList<AppRuntimeView> Apps,
    DateTimeOffset ObservedAtUtc,
    bool IsStale,
    string? Error)
{
    public static RuntimeProjection Empty(DateTimeOffset now, string? error = null) =>
        new([], now, IsStale: true, error ?? "no broker observation yet");

    public AppRuntimeView? Find(string appId) =>
        Apps.FirstOrDefault(app => string.Equals(app.AppId, appId, StringComparison.Ordinal));

    /// <summary>
    /// Converts a previous projection to a stale view after a timeout/disconnect. Previous PIDs become
    /// explicitly historical; no current PID or health claim is retained.
    /// </summary>
    public RuntimeProjection AsStale(DateTimeOffset now, string? error)
    {
        var staleApps = Apps.Select(app =>
        {
            var historical = app.CurrentPid > 0 ? app.CurrentPid : app.LastPid;
            return app with
            {
                State = RuntimeDisplayState.Stale,
                StatusText = "STALE",
                CurrentPid = 0,
                LastPid = historical,
                Registered = false,
                Reason = "broker observation unavailable or stale",
                ObservedAtUtc = app.ObservedAtUtc,
                Age = now - app.ObservedAtUtc,
                IsStale = true,
            };
        }).ToArray();
        return new RuntimeProjection(staleApps, ObservedAtUtc, IsStale: true, error);
    }
}
