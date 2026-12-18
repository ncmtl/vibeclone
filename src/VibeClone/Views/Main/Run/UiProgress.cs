using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace VibeClone.Views.Main.Run;

/// <summary>
/// Progress reports handled on the UI thread, in the order given, from any thread (like <see cref="Progress{T}"/>),
/// and <see cref="Handled"/> to wait for them: a run may end before its last reports are handled, they must not come
/// after its end.
/// </summary>
public sealed class UiProgress<T>(Action<T> handler) : IProgress<T>
{
    private readonly Lock _lock = new();
    // The last report posted: the reports are handled in order, so all of them once this one is.
    private Task _last = Task.CompletedTask;

    public void Report(T value)
    {
        lock (_lock) _last = Dispatcher.UIThread.InvokeAsync(() => handler(value)).GetTask();
    }

    /// <summary>Completes once every report given so far has been handled.</summary>
    public Task Handled
    {
        get { lock (_lock) return _last; }
    }
}
