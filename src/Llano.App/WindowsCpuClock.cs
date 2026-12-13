using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Llano.App;

internal sealed class WindowsCpuClock
{
    private const uint FormatDoubleWithoutCap = 0x00000200 | 0x00008000;
    private IntPtr query;
    private IntPtr performance;
    private double nominalMhz;
    private Task<double?>? pending;
    private Task cleanup = Task.CompletedTask;
    private long startedAt;
    private long lastSampleAt;
    private long nextSample;
    private double? lastMhz;

    // Called by the dispatcher. A slow PDH provider must not stall the UI or the fan sensor worker.
    public double? ReadMhz()
    {
        if (!cleanup.IsCompleted) return null;
        long now = Stopwatch.GetTimestamp();
        if (pending is null || pending.IsCompleted)
        {
            if (pending is not null)
            {
                lastMhz = pending.Result;
                lastSampleAt = startedAt;
            }
            if (now >= nextSample)
            {
                startedAt = now;
                nextSample = now + Stopwatch.Frequency * 3 / 4;
                pending = Task.Run(Collect);
            }
        }
        return now - lastSampleAt <= 5 * Stopwatch.Frequency ? lastMhz : null;
    }

    public Task StopAsync()
    {
        if (pending is not { } reading) return cleanup;
        pending = null;
        lastMhz = null;
        // Keep the common disabled path free of task and closure allocations.
        return cleanup = CloseAfterReadAsync(reading);
    }

    private Task CloseAfterReadAsync(Task reading) => Task.Run(async () =>
    {
        // Never close a query during collection, even if the overlay is toggled rapidly.
        try { await reading.ConfigureAwait(false); }
        finally
        {
            CloseQuery();
            nextSample = 0;
        }
    });

    private double? Collect()
    {
        try { return ReadCounter(); }
        catch (Exception error)
        {
            Debug.WriteLine($"Windows CPU clock unavailable: {error.Message}");
            CloseQuery();
            nextSample = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30;
            return null;
        }
    }

    private double? ReadCounter()
    {
        if (query == IntPtr.Zero)
        {
            if (!Open())
            {
                CloseQuery();
                nextSample = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30;
            }
            return null;
        }

        // The first collection primes the counter. Later samples measure performance
        // relative to nominal speed, including percentages above 100 during boost.
        if (PdhCollectQueryData(query) != 0 ||
            PdhGetFormattedCounterValue(performance, FormatDoubleWithoutCap, IntPtr.Zero, out var sample) != 0 ||
            sample.Status > 1 || !double.IsFinite(sample.Value) || sample.Value <= 0)
            return null;
        return nominalMhz * sample.Value / 100;
    }

    private void CloseQuery()
    {
        if (query != IntPtr.Zero) PdhCloseQuery(query);
        query = IntPtr.Zero;
    }

    private bool Open()
    {
        if (ReadNominalMhz() is not double nominal ||
            PdhOpenQuery(IntPtr.Zero, UIntPtr.Zero, out query) != 0 ||
            PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Performance", UIntPtr.Zero, out performance) != 0 ||
            PdhCollectQueryData(query) != 0) return false;
        nominalMhz = nominal;
        return true;
    }

    private static double? ReadNominalMhz()
    {
        const int processorInformation = 11;
        var processors = new ProcessorPowerInformation[GetActiveProcessorCount(ushort.MaxValue)];
        if (processors.Length == 0 || CallNtPowerInformation(processorInformation, IntPtr.Zero, 0,
            processors, (uint)(processors.Length * Marshal.SizeOf<ProcessorPowerInformation>())) != 0) return null;
        return processors.Where(cpu => cpu.MaxMhz > 0).Average(cpu => (double?)cpu.MaxMhz);
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct FormattedCounter
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorPowerInformation
    {
        public uint Number, MaxMhz, CurrentMhz, MhzLimit, MaxIdleState, CurrentIdleState;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputLength,
        [Out] ProcessorPowerInformation[] output, uint outputLength);

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW")]
    private static extern uint PdhOpenQuery(IntPtr dataSource, UIntPtr userData, out IntPtr handle);

    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounter(IntPtr handle, string path, UIntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr handle);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out FormattedCounter value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr handle);
}
