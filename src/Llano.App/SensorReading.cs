namespace Llano.App;

internal sealed record SensorReading(string Id, Component Component, string Hardware, string Name,
    string Unit, double? Value, TimeSpan SampledAt)
{
    public string Caption => $"{Hardware} / {Name}";
    public string Display => Value is { } value ? $"{value:0.#} {Unit}".TrimEnd() : "Unavailable";
}

internal sealed class SensorSnapshot(SensorReading[] readings, string status)
{
    public static SensorSnapshot Empty { get; } = new([], "Waiting for hardware readings…");

    public SensorReading[] Readings { get; } = readings;
    public string Status { get; } = status;
    public SensorReading[] TemperatureSensors { get; } = readings.Where(reading => reading.Unit == "°C").ToArray();
}
