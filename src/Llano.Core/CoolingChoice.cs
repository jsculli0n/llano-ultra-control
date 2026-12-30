using System.Text.Json.Serialization;

namespace Llano.Core;

// What a rule, a shortcut or a menu item selects: a built-in mode, or a saved profile by name.
public sealed record CoolingChoice(CoolingMode? Mode = null, string? Profile = null)
{
    public bool IsValid() => Mode is { } mode ? Enum.IsDefined(mode) && Profile is null
        : Profile is { Length: > 0 and <= 64 } && !string.IsNullOrWhiteSpace(Profile);

    [JsonIgnore]
    public string Label => Mode?.ToString() ?? Profile ?? "";
}

public sealed record AppRule(string Program, CoolingChoice Choice)
{
    public const int Maximum = 64;

    public bool IsValid() => Program is { Length: > 0 and <= 128 } && !string.IsNullOrWhiteSpace(Program) &&
        Program.AsSpan().IndexOfAny('\\', '/') < 0 && Choice?.IsValid() == true;
}
