namespace Llano.Core;

// Caps the speed that a preset or curve asks for. High temperatures lift the cap until the laptop has cooled down.
public sealed class NoiseLimiter
{
    private const double CpuHot = 92, GpuHot = 84, Margin = 7;
    private static readonly TimeSpan HotDelay = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan CoolDelay = TimeSpan.FromSeconds(30);
    private TimeSpan? hotSince;
    private TimeSpan? coolSince;

    public bool Lifted { get; private set; }
    public bool Limiting { get; private set; }

    public void Reset()
    {
        Lifted = Limiting = false;
        hotSince = coolSince = null;
    }

    public FanDecision Apply(FanDecision decision, NoiseLimitSettings settings, int hour, TimeSpan now, double? cpu, double? gpu)
    {
        // Fixed speeds are the user's own choice. Without a CPU reading there is no way to tell when to lift the cap.
        if (decision is not { State: FanState.Smart, TargetRpm: int target } || !settings.AppliesAt(hour) || cpu is not { } celsius)
        {
            Reset();
            return decision;
        }
        bool hot = celsius >= CpuHot || gpu >= GpuHot;
        bool cool = celsius < CpuHot - Margin && !(gpu >= GpuHot - Margin);
        hotSince = hot ? hotSince ?? now : null;
        coolSince = cool ? coolSince ?? now : null;
        if (decision.Motion == FanMotion.HighTemperature || now - hotSince >= HotDelay) Lifted = true;
        else if (now - coolSince >= CoolDelay) Lifted = false;
        Limiting = !Lifted && target > settings.MaximumRpm;
        return Limiting ? decision with { TargetRpm = settings.MaximumRpm } : decision;
    }
}
