using System.Diagnostics;

namespace Llano.App;

// Runs one background operation at a time. A new one waits for the previous one to finish its cleanup.
// Start and StopAsync are called from a single thread.
internal sealed class RestartableWorker
{
    private Task worker = Task.CompletedTask;
    private CancellationTokenSource? active;

    public bool Started => active is not null;

    public void Start(Func<CancellationToken, Task> run)
    {
        Cancel();
        var source = active = new CancellationTokenSource();
        var stop = source.Token;
        Task previous = worker;
        worker = Task.Run(async () =>
        {
            await previous;
            if (stop.IsCancellationRequested) return;
            // A failure must not reach the next operation, which waits for this task.
            try { await run(stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception error) { Debug.WriteLine(error); }
        });
    }

    // The task completes after the last operation has cleaned up. It never fails.
    public Task StopAsync()
    {
        Cancel();
        return worker;
    }

    private void Cancel()
    {
        if (active is not { } source) return;
        active = null;
        source.Cancel();
        _ = worker.ContinueWith(_ => source.Dispose(), TaskScheduler.Default);
    }
}
