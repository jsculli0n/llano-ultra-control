using System.Diagnostics;
using LibreHardwareMonitor.Hardware;
using Llano.Core;

namespace Llano.App;

internal sealed class SensorMonitor
{
    private readonly Stopwatch clock;
    private SensorSnapshot snapshot = SensorSnapshot.Empty;
    private volatile SensorDemand? demand;
    public SensorSnapshot Snapshot => Volatile.Read(ref snapshot);

    public SensorMonitor(Stopwatch clock) => this.clock = clock;

    public void SetDemand(bool detailed, bool allFields, StatsMetrics overlay, bool enabled = true, bool idle = false)
    {
        if (!enabled) demand = null;
        else if (demand is not { } current || current.ExtendedHardware != detailed ||
            current.AllFields != allFields || current.Overlay != overlay || current.Idle != idle)
            demand = new(detailed, allFields, overlay, idle);
    }

    public async Task RunAsync(CancellationToken stop, bool cpuOnly = false)
    {
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = !cpuOnly
        };
        bool opened = false;
        bool attemptedOpen = false;
        TimeSpan? lastSample = null;

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            do
            {
                // Simulation supplies its own samples. A demo-only session never opens the sensor drivers.
                if (demand is not { } requested)
                {
                    Volatile.Write(ref snapshot, SensorSnapshot.Empty);
                    lastSample = null;
                    continue;
                }
                // Keep the one-second timer so a change in demand is picked up promptly.
                if (!requested.IsDue(clock.Elapsed, lastSample)) continue;
                if (!attemptedOpen)
                {
                    attemptedOpen = true;
                    try { computer.Open(); opened = true; }
                    catch (Exception error)
                    {
                        Debug.WriteLine($"LibreHardwareMonitor initialization failed ({error.GetType().Name}, 0x{error.HResult:X8}).");
                    }
                }
                var readings = new List<SensorReading>();
                var sampledAt = clock.Elapsed;
                lastSample = sampledAt;
                if (opened)
                {
                    try
                    {
                        if (!cpuOnly)
                        {
                            computer.IsMemoryEnabled = requested.NeedsMemory;
                            computer.IsMotherboardEnabled = requested.ExtendedHardware;
                            computer.IsStorageEnabled = requested.ExtendedHardware;
                        }
                        foreach (var hardware in computer.Hardware)
                        {
                            Component? component = hardware.HardwareType switch
                            {
                                HardwareType.Cpu => Component.Cpu,
                                HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuNvidia => Component.Gpu,
                                HardwareType.Memory => Component.Memory,
                                HardwareType.Motherboard or HardwareType.SuperIO => Component.Motherboard,
                                HardwareType.Storage => Component.Storage,
                                _ => null
                            };
                            if (component is { } kind) ReadHardware(hardware, kind, readings, sampledAt, requested);
                        }
                    }
                    catch (Exception e) when (!stop.IsCancellationRequested)
                    {
                        Debug.WriteLine(e);
                    }
                }
                bool shared = false;
                // One malformed shared-memory update must not end the sensor worker.
                try { shared = !cpuOnly && HwinfoTemperatures.TryRead(readings, clock.Elapsed); }
                catch (Exception e) { Debug.WriteLine(e); }
                var unique = readings.DistinctBy(reading => reading.Id)
                    .OrderBy(reading => reading.Component).ThenBy(reading => reading.Hardware)
                    .ThenBy(reading => reading.Name).ToArray();
                string status = opened
                    ? shared ? "LibreHardwareMonitor and HWiNFO shared memory" : "LibreHardwareMonitor"
                    : shared ? "HWiNFO shared memory. LibreHardwareMonitor could not start." : "LibreHardwareMonitor could not start.";
                if (!unique.Any(r => r is { Component: Component.Cpu, Unit: "°C", Value: not null }))
                    status += " · CPU temperature unavailable. See Sensors for help.";
                Volatile.Write(ref snapshot, new(unique, status));
            } while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            try { if (attemptedOpen) computer.Close(); }
            catch (Exception e) { Debug.WriteLine(e); }
        }
    }

    private static void ReadHardware(IHardware hardware, Component component,
        List<SensorReading> readings, TimeSpan sampledAt, SensorDemand requested)
    {
        try
        {
            hardware.Update();
            foreach (var sensor in hardware.Sensors)
            {
                string? unit = sensor.SensorType switch
                {
                    SensorType.Temperature => "°C",
                    SensorType.Load or SensorType.Control or SensorType.Level => "%",
                    SensorType.Fan => "RPM",
                    SensorType.Clock => "MHz",
                    SensorType.Power => "W",
                    SensorType.Voltage => "V",
                    SensorType.Data => "GB",
                    SensorType.SmallData => "MB",
                    SensorType.Throughput => "B/s",
                    _ => null
                };
                if (unit is not null && requested.Includes(component, unit))
                {
                    double? value = sensor.Value is { } v && float.IsFinite(v) &&
                        SensorSelection.IsBelievable(component, unit, sensor.Name, v) ? v : null;
                    readings.Add(new($"lhm:{sensor.Identifier}", component, hardware.Name, sensor.Name, unit, value, sampledAt));
                }
            }
        }
        catch (Exception e) { Debug.WriteLine(e); }

        foreach (var child in hardware.SubHardware) ReadHardware(child, component, readings, sampledAt, requested);
    }
}
