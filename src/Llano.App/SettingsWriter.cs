using Llano.Core;

namespace Llano.App;

// Each edit supplies a complete snapshot. Only the latest one needs to follow a slow disk write.
internal sealed class SettingsWriter(Action<AppSettings> save)
{
    private readonly Lock gate = new();
    private AppSettings? pending;
    private Task<Exception?>? worker;

    public Task<Exception?> Enqueue(AppSettings snapshot)
    {
        lock (gate)
        {
            pending = snapshot;
            return worker ??= Task.Run(Drain);
        }
    }

    private Exception? Drain()
    {
        while (true)
        {
            AppSettings snapshot;
            lock (gate)
            {
                snapshot = pending!;
                pending = null;
            }

            // Never hold the queue lock during validation, serialization or the durable flush.
            Exception? failure = null;
            try { save(snapshot); }
            catch (Exception error) { failure = error; }

            lock (gate)
            {
                if (pending is not null) continue;
                // Retire under the same lock as Enqueue so an edit cannot miss the last write.
                worker = null;
                return failure;
            }
        }
    }
}
