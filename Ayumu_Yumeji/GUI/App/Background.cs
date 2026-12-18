using System.Collections.Concurrent;

namespace Ayumu_Yumeji.GUI;

internal sealed class Background<T> where T : class
{
    private sealed class Run
    {
        public readonly CancellationTokenSource Cancel = new();
        public volatile int Done, Total = -1;
        public Task Task = Task.CompletedTask;
    }

    private Run? _run;
    private readonly ConcurrentQueue<(Run Run, T? Result, Exception? Error)> _finished = new();

    public bool Running => _run != null;

    public void Start(Func<CancellationToken, Action<int, int>, T> work)
    {
        Cancel();
        var run = _run = new Run();
        var token = run.Cancel.Token;
        run.Task = Task.Run(() =>
        {
            try { _finished.Enqueue((run, work(token, (done, total) => (run.Done, run.Total) = (done, total)), null)); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { _finished.Enqueue((run, null, ex)); }
        });
    }

    public bool Wait(int milliseconds = Timeout.Infinite) => _run == null || _run.Task.Wait(milliseconds);

    public void Cancel()
    {
        _run?.Cancel.Cancel();
        _run = null;
    }

    public bool TryTake(out T? result, out Exception? error)
    {
        while (_finished.TryDequeue(out var finished))
        {
            if (!ReferenceEquals(finished.Run, _run)) continue;
            _run = null;
            (result, error) = (finished.Result, finished.Error);
            return true;
        }
        (result, error) = (null, null);
        return false;
    }

    public (int Done, int Total)? Progress => _run is { Total: >= 0 } run ? (run.Done, run.Total) : null;
}
