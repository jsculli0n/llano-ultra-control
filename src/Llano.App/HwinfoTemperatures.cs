using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using System.Text;

namespace Llano.App;

// Based on the MIT-licensed Llano Ultra Monitor shared-memory reader.
internal static class HwinfoTemperatures
{
    private const uint Signature = 0x53695748;
    private const int HeaderLength = 44;
    private const int SensorPrefixSize = 264;
    private const int ReadingPrefixSize = 292;
    private const int MaximumLength = 16 * 1024 * 1024;

    [SupportedOSPlatform("windows")]
    public static bool TryRead(List<SensorReading> readings, TimeSpan monotonicNow)
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2", MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            return TryRead(view, readings, monotonicNow, DateTimeOffset.UtcNow);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    // Another program writes this memory, so check every offset and count before using it.
    internal static bool TryRead(UnmanagedMemoryAccessor view, List<SensorReading> readings, TimeSpan monotonicNow, DateTimeOffset now)
    {
        if (view.Capacity < HeaderLength || view.ReadUInt32(0) != Signature || view.ReadUInt32(4) is not (1 or 2))
            return false;

        long timestamp = view.ReadInt64(12);
        long age = now.ToUnixTimeSeconds() - timestamp;
        if (timestamp <= 0 || age is < -1 or > 5) return false;
        TimeSpan measuredAt = monotonicNow - TimeSpan.FromSeconds(Math.Max(0, age));
        uint sensorOffset = view.ReadUInt32(20), sensorStride = view.ReadUInt32(24), sensorCount = view.ReadUInt32(28);
        uint readingOffset = view.ReadUInt32(32), readingStride = view.ReadUInt32(36), readingCount = view.ReadUInt32(40);
        if (!SectionFits(view.Capacity, sensorOffset, sensorStride, sensorCount, SensorPrefixSize) ||
            !SectionFits(view.Capacity, readingOffset, readingStride, readingCount, ReadingPrefixSize) ||
            sensorOffset + (long)sensorStride * sensorCount > readingOffset) return false;

        var buffer = new byte[128];
        var devices = new (string Name, uint Id, uint Instance, Component? Kind)[sensorCount];
        for (int i = 0; i < devices.Length; i++)
        {
            long p = sensorOffset + (long)i * sensorStride;
            string name = ReadText(view, p + 8, buffer, 128);
            Component? kind = name.StartsWith("CPU [", StringComparison.OrdinalIgnoreCase) ? Component.Cpu :
                name.StartsWith("GPU [", StringComparison.OrdinalIgnoreCase) ? Component.Gpu : null;
            devices[i] = (name, view.ReadUInt32(p), view.ReadUInt32(p + 4), kind);
        }

        var shared = new List<SensorReading>();
        for (int i = 0; i < readingCount; i++)
        {
            long p = readingOffset + (long)i * readingStride;
            if (view.ReadUInt32(p) != 1) continue;
            uint index = view.ReadUInt32(p + 4);
            if (index >= devices.Length || devices[index].Kind is not { } kind) continue;
            var device = devices[index];
            double value = view.ReadDouble(p + 284);
            string unit = ReadText(view, p + 268, buffer, 16);
            if (unit.EndsWith('F')) value = (value - 32) * 5 / 9;
            else if (!unit.EndsWith('C')) continue;
            if (!double.IsFinite(value) || value is < -40 or > 150) continue;

            string name = ReadText(view, p + 12, buffer, 128);
            uint id = view.ReadUInt32(p + 8);
            shared.Add(new($"hwinfo:{device.Id:X}:{device.Instance:X}:{id:X}", kind,
                $"{device.Name} (HWiNFO)", name, "°C", value, measuredAt));
        }
        if (view.ReadUInt32(0) != Signature || view.ReadInt64(12) != timestamp ||
            view.ReadUInt32(28) != sensorCount || view.ReadUInt32(40) != readingCount) return false;
        readings.AddRange(shared);
        return shared.Count > 0;
    }

    private static bool SectionFits(long capacity, uint offset, uint stride, uint count, int minimumStride) =>
        offset >= HeaderLength && stride >= minimumStride && stride <= MaximumLength && count <= 16384 &&
        offset + (long)stride * count <= Math.Min(capacity, MaximumLength);

    private static string ReadText(UnmanagedMemoryAccessor view, long position, byte[] buffer, int length)
    {
        view.ReadArray(position, buffer, 0, length);
        int end = Array.IndexOf(buffer, (byte)0, 0, length);
        return Encoding.UTF8.GetString(buffer, 0, end < 0 ? length : end).Trim();
    }
}
