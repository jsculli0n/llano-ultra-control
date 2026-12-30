using Llano.Core;

namespace Llano.App;

internal enum Component { Cpu, Gpu, Memory, Motherboard, Storage }

// Hardware selection and displayed fields are independent. A custom curve can
// require storage temperatures without needing every disk counter.
internal sealed record SensorDemand(bool ExtendedHardware, bool AllFields, StatsMetrics Overlay, bool Idle = false)
{
    // Readings stay valid for five seconds, so idle samples remain usable when cooling or the dashboard starts.
    private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(2.5);

    public bool IsDue(TimeSpan now, TimeSpan? lastSample) =>
        !Idle || lastSample is not { } last || now - last >= IdleInterval;

    public bool NeedsMemory => ExtendedHardware || Overlay.HasFlag(StatsMetrics.MemoryUsage);

    public bool Includes(Component component, string unit) => AllFields || unit == "°C" ||
        (component, unit) switch
        {
            (Component.Cpu, "%") => Overlay.HasFlag(StatsMetrics.CpuUsage),
            (Component.Gpu, "%") => (Overlay & (StatsMetrics.GpuUsage | StatsMetrics.GpuClock)) != 0,
            (Component.Memory, "%") => Overlay.HasFlag(StatsMetrics.MemoryUsage),
            (Component.Cpu, "MHz") => Overlay.HasFlag(StatsMetrics.CpuClock),
            (Component.Gpu, "MHz") => Overlay.HasFlag(StatsMetrics.GpuClock),
            (Component.Cpu, "W") => Overlay.HasFlag(StatsMetrics.CpuPower),
            (Component.Gpu, "W") => Overlay.HasFlag(StatsMetrics.GpuPower),
            (Component.Gpu, "GB" or "MB") => Overlay.HasFlag(StatsMetrics.GpuMemory),
            _ => false
        };
}
