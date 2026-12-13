using Llano.Core;

namespace Llano.App;

internal enum Component { Cpu, Gpu, Memory, Motherboard, Storage }

// Hardware selection and displayed fields are independent. A custom curve can
// require storage temperatures without needing every disk counter.
internal sealed record SensorDemand(bool ExtendedHardware, bool AllFields, StatsMetrics Overlay)
{
    public bool NeedsMemory => ExtendedHardware || Overlay.HasFlag(StatsMetrics.MemoryUsage);

    public bool Includes(Component component, string unit) => AllFields || unit == "°C" ||
        (component, unit) switch
        {
            (Component.Cpu, "%") => Overlay.HasFlag(StatsMetrics.CpuUsage),
            (Component.Gpu, "%") => (Overlay & (StatsMetrics.GpuUsage | StatsMetrics.GpuClock)) != 0,
            (Component.Memory, "%") => Overlay.HasFlag(StatsMetrics.MemoryUsage),
            (Component.Cpu, "MHz") => Overlay.HasFlag(StatsMetrics.CpuClock),
            (Component.Gpu, "MHz") => Overlay.HasFlag(StatsMetrics.GpuClock),
            _ => false
        };
}
