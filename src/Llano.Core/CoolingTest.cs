namespace Llano.Core;

public sealed record CoolingTestStep(int Rpm, double Cpu, double? Gpu);
public sealed record CoolingTestResult(int? RecommendedRpm, string Summary, CoolingTestStep[] Steps);

// Holds a few speeds under a steady load and finds the slowest one that cools about as well as the fastest.
// The first speed is measured again at the end, because a changed load would make the comparison meaningless.
public sealed class CoolingTest(TimeSpan started)
{
    private static readonly int[] Speeds = [2400, 1900, 1500, 1100, 700, 2400];
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Measure = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan HotDelay = TimeSpan.FromSeconds(4);
    private const int MinimumSamples = 10;
    private const double Tolerance = 3, LoadDrift = 4;
    private readonly List<CoolingTestStep> steps = [];
    private TimeSpan stepStarted = started;
    private TimeSpan lastReading = started;
    private double cpuTotal, gpuTotal;
    private int cpuCount, gpuCount;
    private TimeSpan? hotSince;

    public static TimeSpan Duration => (Settle + Measure) * Speeds.Length;
    public int Rpm => Speeds[Math.Min(steps.Count, Speeds.Length - 1)];
    public int Step => Math.Min(steps.Count + 1, Speeds.Length);
    public static int StepCount => Speeds.Length;
    public TimeSpan Remaining(TimeSpan now) => (Settle + Measure) * (Speeds.Length - steps.Count) - (now - stepStarted);

    public CoolingTestResult? Update(TimeSpan now, double? cpu, double? gpu)
    {
        if (cpu is not { } celsius)
            return now - lastReading > LongestGap ? Stop("The CPU temperature was lost, so the test stopped.") : null;
        lastReading = now;
        // Slower speeds are tested later, so protect the laptop before finishing the comparison.
        bool tooHot = steps.Count > 0 && Rpm < steps[0].Rpm && (celsius >= 97 || gpu >= 89);
        hotSince = tooHot ? hotSince ?? now : null;
        if (now - hotSince >= HotDelay)
            return Finish($"{Rpm:N0} RPM got too hot, so slower speeds were skipped.");
        TimeSpan elapsed = now - stepStarted;
        if (elapsed < Settle) return null;
        cpuTotal += celsius;
        cpuCount++;
        if (gpu is { } graphics)
        {
            gpuTotal += graphics;
            gpuCount++;
        }
        if (elapsed < Settle + Measure || cpuCount < MinimumSamples) return null;
        steps.Add(new(Rpm, cpuTotal / cpuCount, gpuCount >= MinimumSamples ? gpuTotal / gpuCount : null));
        cpuTotal = gpuTotal = 0;
        cpuCount = gpuCount = 0;
        stepStarted = now;
        return steps.Count < Speeds.Length ? null : Finish("");
    }

    private CoolingTestResult Stop(string reason) => new(null, reason, [.. steps]);

    private CoolingTestResult Finish(string note)
    {
        var baseline = steps[0];
        CoolingTestStep[] compared = [.. steps.Take(Speeds.Length - 1)];
        if (steps.Count == Speeds.Length)
        {
            var repeat = steps[^1];
            if (Math.Abs(repeat.Cpu - baseline.Cpu) > LoadDrift || Math.Abs((repeat.Gpu ?? 0) - (baseline.Gpu ?? 0)) > LoadDrift)
                return new(null, "The load changed during the test, so the speeds can’t be compared. Try again with a steadier load.", compared);
        }
        if (baseline.Cpu < 60 && baseline.Gpu is not >= 55)
            return new(null, "The laptop stayed too cool to show a difference. Start a game or a stress test first.", compared);
        if (baseline.Cpu >= 93)
            return new(null, "The CPU was at its temperature limit even at the fastest speed, so temperatures can’t show which speed is enough.", compared);
        // Stop at the first speed that is clearly warmer. A later dip would only be noise.
        int recommended = baseline.Rpm;
        foreach (var step in compared.Skip(1))
        {
            if (step.Cpu > baseline.Cpu + Tolerance || step.Gpu > baseline.Gpu + Tolerance) break;
            recommended = step.Rpm;
        }
        string result = recommended == baseline.Rpm
            ? $"Every slower speed was more than {Tolerance:0}°C warmer than {baseline.Rpm:N0} RPM."
            : $"{recommended:N0} RPM kept the laptop within {Tolerance:0}°C of {baseline.Rpm:N0} RPM.";
        return new(recommended, note.Length == 0 ? result : $"{result} {note}", compared);
    }
}
