namespace Llano.Core;

public sealed class TemperatureAlert
{
    private static readonly TimeSpan Sustained = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Repeat = TimeSpan.FromMinutes(15);
    private TimeSpan? cpuSince;
    private TimeSpan? gpuSince;
    private TimeSpan? lastAlert;

    public void Reset() => cpuSince = gpuSince = null;

    // Returns the message once per hot spell, and at most every fifteen minutes.
    public string? Update(TimeSpan now, TemperatureAlertSettings settings, double? cpu, double? gpu)
    {
        if (!settings.Enabled)
        {
            Reset();
            return null;
        }
        cpuSince = cpu >= settings.CpuCelsius ? cpuSince ?? now : null;
        gpuSince = gpu >= settings.GpuCelsius ? gpuSince ?? now : null;
        bool cpuHot = now - cpuSince >= Sustained, gpuHot = now - gpuSince >= Sustained;
        if (!cpuHot && !gpuHot || now - lastAlert < Repeat) return null;
        lastAlert = now;
        return cpuHot && gpuHot ? $"The CPU is at {cpu:0}°C and the GPU is at {gpu:0}°C."
            : cpuHot ? $"The CPU has stayed above {settings.CpuCelsius}°C and is now at {cpu:0}°C."
            : $"The GPU has stayed above {settings.GpuCelsius}°C and is now at {gpu:0}°C.";
    }
}
