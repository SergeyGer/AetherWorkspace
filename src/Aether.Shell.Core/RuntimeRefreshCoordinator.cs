namespace Aether.Shell.Core;

/// <summary>
/// Serializes UI refresh generations so a slow older broker observation can never overwrite a newer
/// stop/restart/refresh projection. Callers begin a refresh, perform I/O, then try to commit; only
/// the latest generation is accepted. Invalidate() cancels obsolete work on disconnect/close.
/// </summary>
public sealed class RuntimeRefreshCoordinator
{
    private readonly object _gate = new();
    private long _generation;

    public long BeginRefresh() => Interlocked.Increment(ref _generation);

    public bool IsCurrent(long generation) => Volatile.Read(ref _generation) == generation;

    public bool TryCommit(long generation, RuntimeProjection projection, out RuntimeProjection? committed)
    {
        lock (_gate)
        {
            if (generation != _generation)
            {
                committed = null;
                return false;
            }

            committed = projection;
            return true;
        }
    }

    public void Invalidate() => Interlocked.Increment(ref _generation);
}
