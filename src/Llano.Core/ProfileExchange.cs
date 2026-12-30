using System.Text.Json;
using System.Text.Json.Serialization;

namespace Llano.Core;

// The file people save and share. It holds curves and lighting presets only, never rules or program names.
public static class ProfileExchange
{
    private const string Format = "llano-ultra-control-profiles";
    private const int MaximumBytes = 1024 * 1024;
    private const int MaximumItems = 200;
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record Document(string Format, int Version, FanProfile[] Profiles, LightingPreset[] LightingPresets);

    public static byte[] Write(AppSettings settings) =>
        JsonSerializer.SerializeToUtf8Bytes(new Document(Format, 1, settings.Profiles, settings.LightingPresets), Json);

    public static AppSettings Merge(AppSettings settings, Stream file, SpeedLimits limits, out int curves, out int lights)
    {
        if (file.Length > MaximumBytes) throw new InvalidDataException("The file is too large.");
        Document? document;
        try { document = JsonSerializer.Deserialize<Document>(file, Json); }
        catch (JsonException error) { throw new InvalidDataException("This isn’t a file exported from Llano Ultra Control.", error); }
        if (document is not { Format: Format, Profiles: not null, LightingPresets: not null })
            throw new InvalidDataException("This isn’t a file exported from Llano Ultra Control.");
        if (document.Version != 1) throw new InvalidDataException("This file needs a newer version of the app.");
        if (document.Profiles.Any(p => p is null || p.Mode == FanMode.Automatic || p.Validate(limits, requireSensors: false) is not null) ||
            document.LightingPresets.Any(p => p?.IsValid() != true))
            throw new InvalidDataException("The file has a curve or lighting preset that isn’t valid.");

        var profiles = Add(settings.Profiles, document.Profiles, p => p.Name, (p, name) => p with { Name = name }, 64, out curves);
        var presets = Add(settings.LightingPresets, document.LightingPresets, p => p.Name, (p, name) => p with { Name = name }, 32, out lights);
        return settings with { Profiles = profiles, LightingPresets = presets };
    }

    // Existing items are never replaced. A different item with a used name gets a number.
    private static T[] Add<T>(T[] existing, T[] incoming, Func<T, string> nameOf, Func<T, string, T> rename, int maximumName, out int added)
    {
        var result = new List<T>(existing);
        var names = existing.Select(nameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var contents = existing.Select(Content).ToHashSet(StringComparer.Ordinal);
        foreach (var item in incoming)
        {
            if (!contents.Add(Content(item))) continue;
            string name = nameOf(item);
            for (int number = 2; !names.Add(name); number++)
            {
                string suffix = $" ({number})";
                string stem = nameOf(item);
                name = stem[..Math.Min(stem.Length, maximumName - suffix.Length)] + suffix;
            }
            result.Add(rename(item, name));
        }
        added = result.Count - existing.Length;
        if (result.Count > MaximumItems) throw new InvalidDataException($"The app can hold up to {MaximumItems} saved items of each kind.");
        return added == 0 ? existing : [.. result];

        // A renamed copy counts as the same item, so importing a file twice adds nothing the second time.
        string Content(T item) => JsonSerializer.Serialize(rename(item, ""), Json);
    }
}
