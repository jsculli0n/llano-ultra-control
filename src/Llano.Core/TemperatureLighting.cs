namespace Llano.Core;

public enum HeatLevel { Cool, Warm, Hot }

// The cooler has five fixed colours, so the lights step between blue, amber and red.
public sealed class TemperatureLighting
{
    // Limits USB writes when the temperature hovers around a boundary.
    private static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(30);
    private const double Margin = 5;
    private HeatLevel? applied;
    private TimeSpan? lastRequest;

    public static string ColorFor(HeatLevel level) => V12UltraStatus.Palette[level switch
    {
        HeatLevel.Cool => 1,
        HeatLevel.Warm => 4,
        _ => 0
    }];

    public void Reset()
    {
        applied = null;
        lastRequest = null;
    }

    public void Confirm(HeatLevel level) => applied = level;

    // Returns a level when the lights need to change. Call Confirm after the cooler accepts it.
    public HeatLevel? Update(TimeSpan now, double? cpu, double? gpu)
    {
        if (cpu is null && gpu is null) return null;
        // Laptop GPUs run cooler than CPUs, so compare them on the CPU scale.
        double heat = Math.Max(cpu ?? double.MinValue, gpu + 8 ?? double.MinValue);
        var level = Level(heat);
        if (applied is { } current && level < current)
        {
            var delayed = Level(heat + Margin);
            level = delayed < current ? delayed : current;
        }
        if (level == applied || now - lastRequest < MinimumInterval) return null;
        lastRequest = now;
        return level;
    }

    private static HeatLevel Level(double celsius) => celsius >= 82 ? HeatLevel.Hot : celsius >= 65 ? HeatLevel.Warm : HeatLevel.Cool;
}
