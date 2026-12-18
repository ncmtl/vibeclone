namespace VibeClone.Rclone.Cli.Tests;

/// <summary>
/// Stands for the UI thread's context (Avalonia's dispatcher): counts the continuations posted to it, and runs them on
/// the thread pool so nothing hangs. The rclone code must never come back to the context it was called from: what it
/// does once rclone answers (reading its lines, parsing listings, comparing) would otherwise run on the UI thread.
/// </summary>
public sealed class RecordingSynchronizationContext : SynchronizationContext
{
    private int _posts;

    /// <summary>Continuations posted (or sent) to this context so far.</summary>
    public int Posts => Volatile.Read(ref _posts);

    public override void Post(SendOrPostCallback d, object? state)
    {
        Interlocked.Increment(ref _posts);
        ThreadPool.QueueUserWorkItem(_ => d(state));
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        Interlocked.Increment(ref _posts);
        d(state);
    }

    /// <summary>Starts <paramref name="start"/> on this context (as from the UI thread) and returns its task.</summary>
    public Task<T> Start<T>(Func<Task<T>> start)
    {
        var previous = Current;
        SetSynchronizationContext(this);
        try
        {
            return start();
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }
}
