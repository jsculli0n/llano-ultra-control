using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Text;
using Llano.App;
using static Check;

internal static class SensorChecks
{
    private static readonly SensorFreshness Now = new(TimeSpan.FromSeconds(100), TimeSpan.Zero);

    private static SensorReading Reading(string id, Component component, string name, double? value,
        string unit = "°C", string hardware = "Device", double at = 100) =>
        new(id, component, hardware, name, unit, value, TimeSpan.FromSeconds(at));

    public static void Run()
    {
        CheckSelection();
        CheckMissingAmdDriver();
        CheckHwinfo();
    }

    private static void CheckSelection()
    {
        SensorReading[] sensors =
        [
            Reading("lhm:/intelcpu/0/temperature/0", Component.Cpu, "CPU Core #1", 99),
            Reading("lhm:/intelcpu/0/temperature/8", Component.Cpu, "Core Average", 60),
            Reading("lhm:/intelcpu/0/temperature/9", Component.Cpu, "CPU Package", 70),
            Reading("hwinfo:1:0:1", Component.Cpu, "CPU Package", 90),
            Reading("lhm:/gpu-intel-integrated/0/temperature/0", Component.Gpu, "GPU Core", 80, hardware: "Intel UHD"),
            Reading("lhm:/gpu-nvidia/0/temperature/2", Component.Gpu, "GPU Hot Spot", 75, hardware: "NVIDIA GeForce RTX"),
            Reading("lhm:/gpu-nvidia/0/temperature/0", Component.Gpu, "GPU Core", 62, hardware: "NVIDIA GeForce RTX")
        ];
        string? Preferred(SensorReading[] list, Component component, SensorFreshness freshness) =>
            SensorSelection.PreferredTemperature(list, component, freshness)?.Id;
        Equal("lhm:/intelcpu/0/temperature/9", Preferred(sensors, Component.Cpu, Now), "prefer the CPU package over cores and duplicates");
        Equal("lhm:/gpu-nvidia/0/temperature/0", Preferred(sensors, Component.Gpu, Now), "prefer the graphics card's core temperature");
        Equal("lhm:/gpu-intel-integrated/0/temperature/0", Preferred(sensors[..5], Component.Gpu, Now), "use integrated graphics when it is all there is");
        Equal(null, Preferred(sensors[..1], Component.Cpu, Now), "a single core is not a CPU temperature");
        Equal(null, Preferred(sensors, Component.Cpu, Now with { Now = TimeSpan.FromSeconds(106) }), "ignore old samples");
        Equal(null, Preferred(sensors, Component.Cpu, Now with { ValidAfter = TimeSpan.FromSeconds(101) }), "ignore samples from before a wake");
        Equal(null, Preferred([Reading("lhm:a", Component.Cpu, "CPU Package", 151)], Component.Cpu, Now), "ignore an impossible temperature");

        Equal(0d, SensorSelection.Find([Reading("lhm:/gpu-nvidia/0/load/0", Component.Gpu, "GPU Core", 0, "%")], Now,
            Component.Gpu, "%", "gpu core")?.Value, "an idle GPU load of zero is a reading");
        Equal(4000d, SensorSelection.CpuClock([Reading("a", Component.Cpu, "CPU Core #1", 3000, "MHz"),
            Reading("b", Component.Cpu, "CPU Core #2", 5000, "MHz"), Reading("c", Component.Cpu, "Bus Speed", 100, "MHz")], Now),
            "average the core clocks and leave out the bus");
        Equal(null, SensorSelection.CpuPower([Reading("a", Component.Cpu, "CPU Package", 0, "W")], Now), "zero watts means no reading");
    }

    private static void CheckMissingAmdDriver()
    {
        var zero = Reading("lhm:/amdcpu/0/temperature/2", Component.Cpu, "Core (Tctl/Tdie)", 0);
        Equal(null, SensorSelection.PreferredTemperature([zero], Component.Cpu, Now), "zero degrees is a missing driver, not a cold CPU");
        Equal(false, Now.IncludesTemperature(zero), "custom curves reject it too");
        var shared = Reading("hwinfo:1:0:1", Component.Cpu, "CPU (Tctl/Tdie)", 88);
        Equal(shared, SensorSelection.PreferredTemperature([zero, shared], Component.Cpu, Now), "use HWiNFO when the built-in reading is missing");
        Equal(true, Now.IncludesTemperature(zero with { Value = 41 }), "accept the same sensor once it works");
        Equal(true, Now.IncludesTemperature(Reading("lhm:/gpu-nvidia/0/temperature/0", Component.Gpu, "GPU Core", 0)),
            "a sleeping GPU can report zero");
        Equal(true, SensorSelection.IsBelievable(Component.Cpu, "°C", "CPU Core #1 Distance to TjMax", 0), "a CPU at its limit has no headroom left");
    }

    private const int SensorStride = 264, ReadingStride = 316, SensorStart = 44, ReadingStart = SensorStart + 2 * SensorStride;
    private static readonly DateTimeOffset Clock = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static byte[] Hwinfo(params (uint Sensor, string Name, string Unit, double Value)[] entries)
    {
        var data = new byte[ReadingStart + entries.Length * ReadingStride];
        void Number(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        void Text(int offset, string text) => Encoding.UTF8.GetBytes(text).CopyTo(data, offset);
        Number(0, 0x53695748);
        Number(4, 2);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(12), Clock.ToUnixTimeSeconds());
        Number(20, SensorStart);
        Number(24, SensorStride);
        Number(28, 2);
        Number(32, ReadingStart);
        Number(36, ReadingStride);
        Number(40, (uint)entries.Length);
        Number(SensorStart, 0xF0);
        Text(SensorStart + 8, "CPU [#0]: Test");
        Text(SensorStart + SensorStride + 8, "GPU [#0]: Test");
        for (int i = 0; i < entries.Length; i++)
        {
            int start = ReadingStart + i * ReadingStride;
            Number(start, 1);
            Number(start + 4, entries[i].Sensor);
            Number(start + 8, (uint)i);
            Text(start + 12, entries[i].Name);
            Text(start + 268, entries[i].Unit);
            BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(start + 284), entries[i].Value);
        }
        return data;
    }

    private static List<SensorReading>? Read(byte[] data, DateTimeOffset? at = null)
    {
        using var map = MemoryMappedFile.CreateNew(null, data.Length);
        using var view = map.CreateViewAccessor();
        view.WriteArray(0, data, 0, data.Length);
        var readings = new List<SensorReading>();
        bool found = HwinfoTemperatures.TryRead(view, readings, TimeSpan.FromSeconds(100), at ?? Clock);
        Equal(found, readings.Count > 0, "report a result only when there are readings");
        return found ? readings : null;
    }

    private static void CheckHwinfo()
    {
        var valid = Hwinfo((0, "CPU Package", "°C", 71.5), (1, "GPU Temperature", "°F", 140), (0, "Core VID", "V", 1.2), (7, "Lost", "°C", 50));
        var readings = Read(valid)!;
        Equal(2, readings.Count, "read temperatures of known devices only");
        Equal((Component.Cpu, "CPU Package", 71.5), (readings[0].Component, readings[0].Name, readings[0].Value!.Value), "HWiNFO CPU temperature");
        Equal((Component.Gpu, 60d), (readings[1].Component, readings[1].Value!.Value), "convert Fahrenheit");
        Equal(TimeSpan.FromSeconds(97), Read(valid, Clock.AddSeconds(3))![0].SampledAt, "carry the age of the sample");
        Equal(null, Read(valid, Clock.AddSeconds(6)), "ignore a stopped HWiNFO");
        Equal(null, Read(valid, Clock.AddSeconds(-5)), "ignore a time in the future");

        // Another process owns this memory, so no header value may cause a read outside it.
        foreach (int offset in new[] { 0, 4, 20, 24, 28, 32, 36, 40 })
            foreach (uint value in new uint[] { 0, 1, 43, 263, 16385, 0x7FFFFFFF, 0xFFFFFFFF })
            {
                var damaged = (byte[])valid.Clone();
                BinaryPrimitives.WriteUInt32LittleEndian(damaged.AsSpan(offset), value);
                Read(damaged);
            }
        var random = new Random(7);
        for (int pass = 0; pass < 500; pass++)
        {
            var damaged = (byte[])valid.Clone();
            for (int i = 0; i < 8; i++) damaged[random.Next(20, damaged.Length)] = (byte)random.Next(256);
            Read(damaged);
        }
    }
}
