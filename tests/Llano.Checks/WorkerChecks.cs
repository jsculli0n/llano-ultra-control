using Llano.App;
using static Check;

internal static class WorkerChecks
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public static async Task RunAsync()
    {
        var worker = new RestartableWorker();
        Equal(true, worker.StopAsync().IsCompletedSuccessfully, "stop before the first start");

        var failing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Start(_ =>
        {
            failing.SetResult();
            throw new NotSupportedException("unexpected");
        });
        await failing.Task.WaitAsync(Timeout);
        await worker.StopAsync().WaitAsync(Timeout);
        Equal(false, worker.Started, "stopped after a failure");

        // The second operation must wait for the first to clean up, and must run even though an earlier one failed.
        var steps = new List<string>();
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Start(async stop =>
        {
            running.SetResult();
            try { await Task.Delay(System.Threading.Timeout.Infinite, stop); }
            finally
            {
                await release.Task;
                steps.Add("cleaned up");
            }
        });
        await running.Task.WaitAsync(Timeout);
        Equal(true, worker.Started, "running after a failed operation");
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Start(_ =>
        {
            steps.Add("second");
            second.SetResult();
            return Task.CompletedTask;
        });
        Equal(0, steps.Count, "wait for the previous operation");
        release.SetResult();
        await second.Task.WaitAsync(Timeout);
        Equal("cleaned up,second", string.Join(',', steps), "operations never overlap");

        await worker.StopAsync().WaitAsync(Timeout);
        bool ran = false;
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Start(_ => hold.Task);
        worker.Start(_ =>
        {
            ran = true;
            return Task.CompletedTask;
        });
        var stopped = worker.StopAsync();
        hold.SetResult();
        await stopped.WaitAsync(Timeout);
        Equal(false, ran, "an operation stopped while waiting never runs");
    }
}
