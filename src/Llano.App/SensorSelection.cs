namespace Llano.App;

// A reading counts for five seconds. Samples from before a wake or reconnect never count.
internal readonly record struct SensorFreshness(TimeSpan Now, TimeSpan ValidAfter)
{
    private static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(5);

    public bool Includes(SensorReading reading) =>
        reading.SampledAt <= Now && Now - reading.SampledAt <= MaximumAge && reading.SampledAt >= ValidAfter;

    public bool IncludesTemperature(SensorReading reading) => reading.Value is >= -40 and <= 150 and double value &&
        SensorSelection.IsBelievable(reading.Component, reading.Unit, reading.Name, value) && Includes(reading);
}

// Picks one reading out of everything the sensor libraries report.
internal static class SensorSelection
{
    // LibreHardwareMonitor reports 0°C for an AMD CPU when its driver isn't available. Trusting that would hold the
    // fan at its minimum and hide a real reading from HWiNFO or the helper. A distance to the limit can really be zero.
    public static bool IsBelievable(Component component, string unit, string name, double value) =>
        component != Component.Cpu || unit != "°C" || value > 0 || name.Contains("TjMax", StringComparison.OrdinalIgnoreCase);

    // The temperature that automatic cooling, alerts and the dashboard use.
    public static SensorReading? PreferredTemperature(SensorReading[] temperatures, Component component, SensorFreshness freshness)
    {
        SensorReading? best = null;
        (int Device, int Sensor, int Provider, double NegativeTemperature) bestRank = default;
        foreach (var reading in temperatures)
        {
            if (reading.Component != component || !freshness.IncludesTemperature(reading)) continue;
            int sensor = TemperatureRank(reading);
            if (sensor == int.MaxValue) continue;
            // Find one winner per tick. Equal ranks retain device enumeration order.
            var rank = (component == Component.Gpu ? GraphicsPriority(reading) : 0, sensor,
                reading.Id.StartsWith("lhm:", StringComparison.Ordinal) ? 0 : 1, -reading.Value!.Value);
            if (best is not null && rank.CompareTo(bestRank) >= 0) continue;
            best = reading;
            bestRank = rank;
        }
        return best;
    }

    public static SensorReading? Find(SensorReading[] sensors, SensorFreshness freshness,
        Component kind, string unit, string name, string? hardware = null)
    {
        SensorReading? best = null;
        int priority = int.MaxValue;
        foreach (var reading in sensors)
        {
            if (reading.Component != kind || reading.Unit != unit || !reading.Value.HasValue ||
                !reading.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                hardware is not null && reading.Hardware != hardware || !freshness.Includes(reading)) continue;
            int rank = kind == Component.Gpu ? GraphicsPriority(reading) : 0;
            if (rank == 0) return reading;
            if (rank >= priority) continue;
            priority = rank;
            best = reading;
        }
        return best;
    }

    public static double? CpuPower(SensorReading[] sensors, SensorFreshness freshness)
    {
        foreach (var reading in sensors)
            if (reading is { Component: Component.Cpu, Unit: "W", Value: > 0, Name: "CPU Package" or "Package" } && freshness.Includes(reading))
                return reading.Value;
        return null;
    }

    public static double? CpuClock(SensorReading[] sensors, SensorFreshness freshness)
    {
        double total = 0;
        int count = 0;
        foreach (var reading in sensors)
        {
            if (reading.Component != Component.Cpu || reading.Unit != "MHz" ||
                reading.Value is not > 0 || !freshness.Includes(reading)) continue;
            if (reading.Name.Equals("Core Average", StringComparison.OrdinalIgnoreCase) ||
                reading.Name.Equals("Average Core Clock", StringComparison.OrdinalIgnoreCase)) return reading.Value;
            if (!reading.Name.StartsWith("CPU Core", StringComparison.OrdinalIgnoreCase) &&
                !reading.Name.StartsWith("Core #", StringComparison.OrdinalIgnoreCase)) continue;
            total += reading.Value.Value;
            count++;
        }
        return count == 0 ? null : total / count;
    }

    public static bool IsHardwareCpuSensor(string id) =>
        id.StartsWith("lhm:/intelcpu/", StringComparison.Ordinal) ||
        id.StartsWith("lhm:/amdcpu/", StringComparison.Ordinal) ||
        id.StartsWith("lhm:/genericcpu/", StringComparison.Ordinal);

    public static int TemperatureRank(SensorReading reading)
    {
        string name = reading.Name.Trim().ToUpperInvariant();
        if (reading.Component == Component.Gpu)
            return name switch
            {
                "GPU CORE" or "GPU TEMPERATURE" or "GPU EDGE" or "GPU EDGE TEMPERATURE" or "TEMPERATURE" => 0,
                "GPU HOT SPOT" or "GPU HOT SPOT TEMPERATURE" or "GPU HOTSPOT TEMPERATURE" or "GPU JUNCTION TEMPERATURE" => 1,
                _ => int.MaxValue
            };
        return name switch
        {
            "CPU PACKAGE" or "CPU (TCTL/TDIE)" or "CORE (TCTL/TDIE)" or "CPU (TDIE)" or "CORE (TDIE)" or "PACKAGE" => 0,
            "CORE MAX" or "CPU DIE (AVERAGE)" or "CCDS MAX (TDIE)" => 1,
            "CPU (TCTL)" or "CORE (TCTL)" or "CORE AVERAGE" => 2,
            _ => int.MaxValue
        };
    }

    private static int GraphicsPriority(SensorReading reading)
    {
        if (reading.Id.StartsWith("lhm:/gpu-intel/", StringComparison.Ordinal) ||
            reading.Id.StartsWith("lhm:/gpu-nvidia/", StringComparison.Ordinal) ||
            reading.Hardware.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
            reading.Hardware.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
            reading.Hardware.Contains("Radeon Pro", StringComparison.OrdinalIgnoreCase)) return 0;
        return reading.Id.StartsWith("lhm:/gpu-intel-integrated/", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
    }
}
