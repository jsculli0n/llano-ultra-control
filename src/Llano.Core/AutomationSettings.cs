namespace Llano.Core;

public sealed record NoiseLimitSettings
{
    public bool Enabled { get; init; }
    public int MaximumRpm { get; init; } = 1500;
    public bool Scheduled { get; init; }
    public int FromHour { get; init; } = 22;
    public int ToHour { get; init; } = 7;

    public bool IsValid(SpeedLimits limits) => limits.ContainsStep(MaximumRpm, MaximumRpm) &&
        FromHour is >= 0 and < 24 && ToHour is >= 0 and < 24;

    // The same start and end hour means the whole day.
    public bool AppliesAt(int hour) => Enabled && (!Scheduled || FromHour == ToHour ||
        (FromHour < ToHour ? hour >= FromHour && hour < ToHour : hour >= FromHour || hour < ToHour));
}

public sealed record TemperatureAlertSettings
{
    public bool Enabled { get; init; } = true;
    public int CpuCelsius { get; init; } = 95;
    public int GpuCelsius { get; init; } = 87;

    public bool IsValid() => CpuCelsius is >= 60 and <= 110 && GpuCelsius is >= 60 and <= 110;
}

public enum ExitAction { KeepSpeed, SetSpeed, TurnOff }

public sealed record ExitSettings
{
    public ExitAction Action { get; init; }
    public int Rpm { get; init; } = 800;

    public bool IsValid(SpeedLimits limits) => Enum.IsDefined(Action) && limits.ContainsStep(Rpm, Rpm);
}

public enum ShortcutAction { Quiet, Balanced, Boost, Manual, PauseOrResume, ToggleOverlay }

// Modifiers use the Windows RegisterHotKey values: 1 Alt, 2 Ctrl, 4 Shift, 8 Windows.
public sealed record Shortcut(ShortcutAction Action, int Modifiers, int Key)
{
    public bool IsValid() => Enum.IsDefined(Action) && Modifiers is > 0 and < 16 && (Modifiers & 3) != 0 && Key is > 0 and < 255;
}
