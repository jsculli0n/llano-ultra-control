using Llano.App;
using Llano.Core;
using System.Runtime.InteropServices;
using static Check;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

if (args is ["--probe"] or ["--listen"])
{
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
    var devices = HidCooler.Find();
    Console.WriteLine($"Found {devices.Count} V12 Ultra HID interface(s).");
    foreach (var device in devices)
    {
        Console.WriteLine(device.Identity);
        if (device.ReadStatus(out string? failure) is { } status)
            Console.WriteLine($"Power: {(status.Powered ? "on" : "off")}. Reported speed setting: {status.SettingRpm} RPM. RGB effect: {status.LightingEffectIndex}, " +
                $"color: {status.LightingColorIndex}, motion level: {status.LightingSpeed + 1}, brightness: {status.BrightnessPercent}%.");
        else Console.WriteLine(failure);
    }
    if (args[0] == "--listen" && devices.Count == 1)
    {
        Console.WriteLine("Listening for 15 seconds. Move the cooler dial or press the RGB mode button.");
        Console.WriteLine(await devices[0].CaptureAsync(CancellationToken.None));
    }
    return devices.Count == 1 ? 0 : 1;
}

var limits = new SpeedLimits(300, 2800, 100);
var curve = new[] { new CurvePoint(40, 800), new CurvePoint(80, 2400) };
var profile = new FanProfile { SharedSensors = ["cpu", "gpu"], SharedCurve = curve, MaximumRpm = 2330 };
var controller = new FanController(limits);

var verifiedLayout = new HidIdentity(0x374A, 0xB101, 0x1601, 0xFF00, 1, 65, 65, 9);
Equal(true, verifiedLayout.Verified, "verified control layout");
var otherId = verifiedLayout with { Vendor = 0xAAAA, Product = 0xBBBB };
var otherUsage = verifiedLayout with { UsagePage = 0xFF01 };
var unverifiedHid = new HidCooler(verifiedLayout with { Revision = 0x1602 }, "");
foreach (var identity in new[] { otherId, otherUsage, verifiedLayout with { Product = 0xB102 },
    verifiedLayout with { Feature = 10 }, verifiedLayout with { Usage = 2 }, unverifiedHid.Identity })
{
    Equal(false, identity.Verified, "reject unverified ID, revision, usage or report size");
    var candidate = new HidCooler(identity, "never-open");
    Equal<V12UltraStatus?>(null, candidate.SetPower(new(800, 1, 1), false, () => true), "no power on unknown layout");
    Throws<IOException>(() => candidate.Apply(new(800, 1, 1), 800, null, () => true), "no speed writes on unknown layout");
    Equal(true, (await candidate.CaptureAsync(default)).Contains("unverified"), "no unknown input capture");
}
var baseline = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "existing" };
var comparison = HidCooler.DescribeAdded(baseline, ["EXISTING", "private-path", "changed", "unavailable", "known"],
    path => path switch
    {
        "private-path" => otherId, "changed" => otherUsage, "unavailable" => null, "known" => verifiedLayout,
        _ => throw new Exception("Existing interfaces must not be inspected")
    });
Equal(true, comparison.Contains("AAAA:BBBB") && comparison.Contains("FF01/0001") &&
    comparison.Contains("Verified V12 Ultra") && comparison.Contains("could not read"), "describe all new collections");
Equal(false, comparison.Contains("private-path"), "omit device paths from USB report");
Equal(true, HidCooler.DescribeAdded(baseline, ["existing"], _ => null).Contains("No new"), "explain unchanged USB list");
Equal<V12UltraStatus?>(null, unverifiedHid.ReadStatus(out string? unverifiedFailure), "skip status on an unverified HID revision");
Equal(true, unverifiedFailure?.Contains("skipped", StringComparison.Ordinal) == true, "explain why the status read was skipped");
if (OperatingSystem.IsWindows())
{
    var missingHid = new HidCooler(verifiedLayout, "");
    Equal<V12UltraStatus?>(null, missingHid.ReadStatus(out string? openFailure), "handle an invalid HID path");
    Equal(true, openFailure?.Contains("Windows error", StringComparison.Ordinal) == true, "include the Windows HID open error");
}
Equal<V12UltraStatus?>(new(800, 1, 1), V12UltraStatus.Decode(Convert.FromHexString("00881400010102144B")), "800 RPM status fixture");
Equal<V12UltraStatus?>(new(1200, 1, 1), V12UltraStatus.Decode(Convert.FromHexString("00882400010102143B")), "1200 RPM status fixture");
Equal<V12UltraStatus?>(null, V12UltraStatus.Decode(Convert.FromHexString("00882400010102143A")), "reject wrong status checksum");
Equal<V12UltraStatus?>(null, V12UltraStatus.Decode(Convert.FromHexString("008824")), "reject a truncated status report");
var softwareStatus = V12UltraStatus.Decode(Convert.FromHexString("00802800010102282B"));
Equal<V12UltraStatus?>(new(1300, 1, 1, SoftwareControl: true, Brightness: 40), softwareStatus, "software control status fixture");
Equal<V12UltraStatus?>(new(1200, 1, 1, LightingEnabled: false),
    V12UltraStatus.Decode(Convert.FromHexString("0088240081010214BB")), "lights-off status fixture");
Equal("0001280001010214BE", Convert.ToHexString(new V12UltraStatus(1200, 1, 1).EncodeCommand(1300, null)), "switch from dial to software");
Equal("0000240001010214C3", Convert.ToHexString(softwareStatus!.EncodeCommand(1200, new(true, LightingEffect.Breathing, "#4080FF", 8))), "software speed and lighting command");
var lightingCommand = new V12UltraStatus(1200, 0, 0).EncodeCommand(null,
    new(true, LightingEffect.ColorChase, V12UltraStatus.Palette[0], 70, 3));
Equal("00002400030003B322", Convert.ToHexString(lightingCommand), "encode motion and brightness without taking fan ownership");
Equal(70, new V12UltraStatus(1200, 0, 0, Brightness: lightingCommand[7]).BrightnessPercent, "normalize hardware brightness");
Equal(0, V12UltraStatus.PaletteIndex("#FF3030"), "preserve old red palette slot");
Equal(4, V12UltraStatus.PaletteIndex("#FFD83D"), "preserve old amber palette slot");
Equal("0000280101010228AA", Convert.ToHexString(softwareStatus!.EncodePowerCommand(false)),
    "turn off without changing the fan or lighting settings");
Equal("0000280001010228AB", Convert.ToHexString((softwareStatus! with { Powered = false }).EncodePowerCommand(true)),
    "turn on without asking for software fan ownership");

Equal(800d, FanController.Interpolate(curve, 20), "interpolate below the first point");
Equal(1600d, FanController.Interpolate(curve, 60), "interpolate between points");
Equal(2400d, FanController.Interpolate(curve, 95), "interpolate above the last point");
Equal(2300, limits.Quantize(2330, 350, 2330), "quantize within a non-step maximum");
Equal(400, limits.Quantize(350, 350, 2330), "quantize within a non-step minimum");
Equal(false, limits.ContainsStep(351, 399), "reject a range with no device step");

controller.Start(profile);
Equal(FanState.WaitingForCooler, controller.Update(At(0), Readings(0, 55, 50), false).State, "wait for the cooler");
Equal(FanState.WaitingForSensors, controller.Update(At(1), Readings(1, null, 50), true).State, "require all sensors before arming");
Equal(1600, controller.Update(At(2), Readings(2, 55, 60), true).NewCommand, "use the hotter temperature");
Equal(null, controller.Update(At(3), Readings(3, 55, 60), true).NewCommand, "suppress repeated RPM writes");
Equal(null, controller.Update(At(4), Readings(4, 57, 50), true).NewCommand, "hold speed within hysteresis");
Equal(null, controller.Update(At(5), Readings(5, 45, 50), true).NewCommand, "start cooldown");
Equal(null, controller.Update(At(14), Readings(14, 45, 50), true).NewCommand, "hold speed for ten seconds");
Equal(1300, controller.Update(At(15), Readings(15, 45, 50), true).NewCommand, "decrease after cooldown and hysteresis");
Equal(2000, controller.Update(At(16), Readings(16, 70, 50), true).NewCommand, "increase on the next tick");
Equal(new FanDecision(FanState.SensorFallback, 2300, 2300),
    controller.Update(At(22), Readings(16, 70, 50), true), "fall back to the profile maximum for stale readings");
Equal(null, controller.Update(At(23), Readings(23, 52, 50), true).NewCommand, "hold fallback RPM during recovery cooldown");
Equal(1400, controller.Update(At(33), Readings(33, 52, 50), true).NewCommand, "recover after fresh samples and cooldown");
Equal(FanState.WaitingForCooler, controller.Update(At(34), Readings(34, 70, 50), false).State, "invalidate on disconnect");
Equal(FanState.WaitingForSensors, controller.Update(At(35), Readings(29, 70, 50), true).State, "require new readings after reconnect");
Equal(2000, controller.Update(At(36), Readings(36, 70, 50), true).NewCommand, "resume after reconnect");
Equal(FanState.DialOverride, controller.Update(At(37), Readings(37, 70, 50), true, true).State, "yield to the physical dial");
Equal(FanState.DialOverride, controller.Update(At(38), Readings(38, 70, 50), true).State, "stay paused after dial override");

var separate = profile with
{
    Mode = FanMode.SeparateCurves,
    CpuSensor = "cpu",
    GpuSensor = "gpu",
    CpuCurve = curve,
    GpuCurve = [new(40, 1300), new(60, 2300)]
};
controller.Start(separate);
Equal(1800, controller.Update(At(1), Readings(1, 55, 50), true).NewCommand, "use the higher CPU/GPU RPM request");
Equal(FanState.SensorFallback, controller.Update(At(2), Readings(2, 60, null), true).State, "flag either separate sensor missing");
controller.Start(profile with { Mode = FanMode.Fixed, FixedRpm = 1270 });
Equal(1300, controller.Update(At(0), Readings(0, null, null), true).NewCommand, "fixed mode works without temperature sensors");
controller.Pause();
Equal(FanState.Paused, controller.Update(At(1), Readings(1, 65, 65), true).State, "pause suppresses commands");

var balanced = CoolingPresets.Create(CoolingMode.Balanced, 0);
controller.Start(balanced);
Equal(FanState.WaitingForSensors, controller.Update(At(0), Readings(0, null, null), true).State, "automatic waits for a CPU input");
Equal(600, controller.Update(At(1), Readings(1, 50, null, automatic: true), true).NewCommand, "automatic starts from CPU alone");
Equal(null, controller.Update(At(2), Readings(2, 98, null, automatic: true), true).NewCommand, "single CPU burst does not send an RPM change");
Equal(null, controller.Update(At(3), Readings(3, 50, null, automatic: true), true).NewCommand, "return to normal without a speed jump");
for (int second = 4; second <= 11; second++)
    Equal(null, controller.Update(At(second), Readings(second, second % 2 == 0 ? 61 : 49, null, automatic: true), true).NewCommand,
        "oscillating temperatures stay inside the speed band");
int previous = 600;
int lastIncrease = 0;
for (int second = 12; second <= 29; second++)
{
    var decision = controller.Update(At(second), Readings(second, 52, 78, automatic: true), true);
    int rpm = decision.TargetRpm!.Value;
    if (rpm != previous)
    {
        Equal(true, rpm > previous && rpm - previous <= 200, "normal ramp increases by at most 200 RPM");
        Equal(true, second - lastIncrease >= 2, "normal ramp waits at least two seconds between increases");
        lastIncrease = second;
    }
    previous = rpm;
}
Equal(true, previous >= 1800, "sustained GPU heat raises RPM with a cool CPU");
for (int second = 30; second < 45; second++)
{
    var decision = controller.Update(At(second), Readings(second, 50, null, automatic: true), true);
    Equal(FanState.Smart, decision.State, "sleeping GPU does not trigger fallback");
    Equal(previous, decision.TargetRpm, "cooldown holds existing speed for 15 seconds");
}
Equal(previous - 100, controller.Update(At(45), Readings(45, 50, null, automatic: true), true).NewCommand, "cooldown steps down by 100 RPM");
Equal(null, controller.Update(At(47), Readings(47, 50, null, automatic: true), true).NewCommand, "cooldown waits at least three seconds between drops");
Equal(previous - 200, controller.Update(At(48), Readings(48, 50, null, automatic: true), true).NewCommand, "cooldown continues without restarting the hold");
Equal(2800, controller.Update(At(54), Readings(54, null, 50, automatic: true), true).NewCommand, "CPU loss triggers immediate fallback even when the GPU is readable");
Equal(2800, controller.Update(At(55), Readings(55, 50, null, automatic: true), true).TargetRpm, "fallback recovery starts with a hold");

controller.Start(balanced);
Equal(1000, controller.Update(At(0), Readings(0, 50, null, automatic: true), true, currentRpm: 1000).NewCommand, "applying a new preset begins at the reported speed");
Equal(null, controller.Update(At(1), Readings(1, 98, null, automatic: true), true).NewCommand, "high-temperature confirmation waits for a second sample");
Equal(null, controller.Update(At(2), Readings(1, 98, null, automatic: true), true).NewCommand, "repeated sample does not confirm critical heat");
Equal(FanMotion.HighTemperature, controller.Update(At(3), Readings(3, 98, null, automatic: true), true).Motion, "sustained critical heat bypasses rate limits");
controller.Start(balanced);
Equal(2800, controller.Update(At(0), Readings(0, 50, 93, automatic: true), true, currentRpm: 600).NewCommand, "extreme GPU heat applies maximum immediately");
Equal(FanState.DialOverride, controller.Update(At(1), Readings(1, 50, 93, automatic: true), true, physicalOverride: true).State, "automatic mode yields to the physical dial");
controller.Start(CoolingPresets.Create(CoolingMode.Quiet, 0));
Equal(new FanDecision(FanState.WaitingForSensors, null, null),
    controller.Update(At(0), Readings(0, null, 45, automatic: true), true), "GPU alone cannot start an automatic preset");
Equal(300, controller.Update(At(1), Readings(1, 50, 45, automatic: true), true).TargetRpm, "quiet holds 300 RPM at light load");
controller.Start(CoolingPresets.Create(CoolingMode.Quiet, 0));
Equal(400, controller.Update(At(0), Readings(0, 49, 45, automatic: true), true, currentRpm: 400).TargetRpm, "quiet starts from the current speed");
Equal(300, controller.Update(At(15), Readings(15, 49, 45, automatic: true), true).TargetRpm, "quiet reaches 300 after cooldown");
controller.Start(CoolingPresets.Create(CoolingMode.Boost, 0));
Equal(1000, controller.Update(At(0), Readings(0, 50, 45, automatic: true), true).NewCommand, "boost runs faster under the same temperatures");
controller.Start(CoolingPresets.Create(CoolingMode.Boost, 0));
Equal(700, controller.Update(At(0), Readings(0, 50, null, automatic: true), true, currentRpm: 700).TargetRpm,
    "boost starts at the observed speed");
Equal(900, controller.Update(At(2), Readings(2, 50, null, automatic: true), true).TargetRpm,
    "boost approaches its minimum at the normal ramp rate");
Equal(1000, controller.Update(At(4), Readings(4, 50, null, automatic: true), true).TargetRpm,
    "boost finishes the last step to its minimum");

controller.Start(balanced, waitForStableTemperatures: true);
Equal(FanState.StabilizingSensors, controller.Update(At(0), Readings(0, 103, 93, automatic: true), true).State,
    "sign-in ignores an initial temperature spike");
Equal(null, controller.Update(At(4), Readings(0, 50, null, automatic: true), true).NewCommand,
    "repeated startup snapshot cannot arm cooling");
Equal(FanState.WaitingForSensors, controller.Update(At(5), Readings(5, null, 50, automatic: true), true).State,
    "a missing CPU resets startup settling without a maximum RPM fallback");
for (int second = 6; second <= 10; second++)
    Equal(null, controller.Update(At(second), Readings(second, 50, null, automatic: true), true, currentRpm: 600).NewCommand,
        "sign-in leaves the fan alone during settling");
Equal(600, controller.Update(At(11), Readings(11, 103, 93, automatic: true), true, currentRpm: 600).NewCommand,
    "a single critical reading when sign-in cooling starts keeps the observed RPM");
Equal(null, controller.Update(At(12), Readings(12, null, 50, automatic: true), true).NewCommand,
    "a brief CPU dropout as sign-in cooling starts does not command maximum RPM");
Equal(null, controller.Update(At(13), Readings(13, 51, null, automatic: true), true).NewCommand,
    "sign-in cooling continues from the same speed when CPU readings return");
Equal(2800, controller.Update(At(17), Readings(17, null, 50, automatic: true), true).NewCommand,
    "the normal loss safeguard applies once sign-in has settled");

controller.Start(balanced, waitForStableTemperatures: true);
for (int second = 0; second < 5; second++)
    controller.Update(At(second), Readings(second, 50, null, automatic: true), true, currentRpm: 600);
Equal(600, controller.Update(At(5), Readings(5, 103, null, automatic: true), true, currentRpm: 600).NewCommand,
    "critical heat at the end of sign-in settling needs confirmation");
controller.Update(At(6), Readings(6, 103, null, automatic: true), true);
Equal(2800, controller.Update(At(7), Readings(7, 103, null, automatic: true), true).NewCommand,
    "continuous critical heat still commands maximum during sign-in");

var startupPower = new SignInPowerOn(At(0));
Equal(false, startupPower.TryAttempt(At(1), null), "sign-in waits for USB status");
Equal(true, startupPower.TryAttempt(At(10), false), "sign-in can turn on a cooler that responds late");
Equal(false, startupPower.TryAttempt(At(11), false), "sign-in backs off between power attempts");
Equal(false, startupPower.TryAttempt(At(13), true), "an already powered cooler needs no command");
Equal(false, startupPower.TryAttempt(At(25), false), "sign-in does not turn the cooler back on after a later manual shutoff");
startupPower = new(At(0));
Equal(true, startupPower.TryAttempt(At(0), false), "first USB power attempt");
Equal(true, startupPower.TryAttempt(At(3), false), "USB power retry");
Equal(true, startupPower.TryAttempt(At(6), false), "final USB power retry");
Equal(false, startupPower.TryAttempt(At(9), false), "sign-in limits USB power retries");
startupPower = new(At(0));
Equal(false, startupPower.TryAttempt(At(45), false), "late connection after sign-in does not turn on the cooler unexpectedly");

CheckAutomation();
CheckNoiseLimit();
CheckTemperatureFeatures();
CheckCoolingTest();
CheckProfileExchange();
SensorChecks.Run();
await WorkerChecks.RunAsync();
Equal(true, new SensorDemand(false, false, StatsMetrics.GpuPower).Includes(Component.Gpu, "W"), "read GPU power for the overlay");
Equal(false, new SensorDemand(false, false, StatsMetrics.GpuPower).Includes(Component.Cpu, "W"), "skip CPU power until it is shown");
Equal(true, new SensorDemand(false, false, StatsMetrics.GpuMemory).Includes(Component.Gpu, "MB"), "read video memory for the overlay");

var background = new SensorDemand(false, false, StatsMetrics.None);
Equal(false, background.NeedsMemory, "idle monitoring skips memory");
Equal(true, background.Includes(Component.Cpu, "°C"), "keep CPU temperature while hidden");
Equal(false, background.Includes(Component.Gpu, "MHz"), "skip unused clocks");
var extended = background with { ExtendedHardware = true };
Equal(true, extended.Includes(Component.Storage, "°C"), "custom storage curve keeps temperature");
Equal(false, extended.Includes(Component.Storage, "B/s"), "custom curve skips throughput");
var stats = background with { Overlay = StatsMetrics.GpuClock | StatsMetrics.MemoryUsage | StatsMetrics.CpuUsage };
Equal(true, stats.NeedsMemory, "memory overlay enables memory");
Equal(true, stats.Includes(Component.Gpu, "%"), "GPU clock can use load to identify the GPU");
Equal(true, stats.Includes(Component.Gpu, "MHz"), "GPU clock included");
Equal(true, stats.Includes(Component.Cpu, "%"), "CPU usage included");
Equal(false, stats.Includes(Component.Cpu, "MHz"), "unrequested CPU clock excluded");
Equal(true, (extended with { AllFields = true }).Includes(Component.Storage, "B/s"), "full sensor page");

Equal(true, background.IsDue(At(1), At(0)), "active monitoring samples every second");
var idle = background with { Idle = true };
Equal(true, idle.IsDue(At(0), null), "idle monitoring takes a first sample");
Equal(false, idle.IsDue(At(2), At(0)), "idle monitoring skips ticks");
Equal(true, idle.IsDue(At(3), At(0)), "idle samples stay inside the five second freshness limit");

var writes = new WriteRetry(3);
Equal(false, writes.Fail(), "retry the first failed fan write");
Equal(false, writes.Fail(), "retry the second failed fan write");
writes.Reset();
Equal(false, writes.Fail(), "a confirmed speed restarts the count");
Equal(false, writes.Fail(), "retry again after a confirmation");
Equal(true, writes.Fail(), "stop after three failures in a row");

ChartPoint[] line = [new(0.1, 5), new(0.2, 9), new(0.3, 1), new(0.4, 6), new(1.1, 7), new(2.1, 3), new(2.2, 3), new(2.3, 3)];
int kept = ChartReduction.Reduce(line, 1);
Equal(true, line[..kept].SequenceEqual([new(0.1, 5), new(0.2, 9), new(0.3, 1), new(0.4, 6), new(1.1, 7), new(2.1, 3), new(2.3, 3)]),
    "chart columns keep their first, extreme and last points in order");
Equal(0, ChartReduction.Reduce([], 1), "an empty chart line stays empty");
var dayLine = Enumerable.Range(0, 8911).Select(i => new ChartPoint(i / 10.0, i == 4321 ? 100 : i % 3)).ToArray();
int dayKept = ChartReduction.Reduce(dayLine, 1);
Console.WriteLine($"A 24-hour chart line draws {dayKept:N0} of {dayLine.Length:N0} points.");
Equal(true, dayKept <= 4 * 892 && dayLine[..dayKept].Contains(new(432.1, 100)), "a single spike survives reduction");
Equal(true, dayLine[..dayKept].Zip(dayLine[1..dayKept]).All(pair => pair.First.X < pair.Second.X), "reduced points stay in time order");

var history = new CoolingHistory();
var historyStart = DateTimeOffset.UnixEpoch;
var fullDay = new CoolingHistory();
var dayEnd = historyStart.AddDays(1);
for (int second = 0; second <= 86400; second++)
    fullDay.Record(new(historyStart.AddSeconds(second), 900, 50, 45), out _);
var chartBuffer = new List<CoolingSample>();
fullDay.CopyViewTo(chartBuffer, dayEnd, CoolingHistory.Retention);
Equal(8911, chartBuffer.Count, "24 hours merges archive and detail without overlap");
long beforeViews = GC.GetAllocatedBytesForCurrentThread();
for (int pass = 0; pass < 100; pass++)
    fullDay.CopyViewTo(chartBuffer, dayEnd, CoolingHistory.Retention);
long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeViews;
Console.WriteLine($"100 warmed 24-hour history copies allocated {allocated:N0} bytes.");
Equal(true, allocated < 4096, "history redraws reuse the chart buffer");
fullDay.CopyViewTo(chartBuffer, dayEnd, At(60));
Equal(61, chartBuffer.Count, "shorter view replaces the previous day");
fullDay.CopyViewTo(chartBuffer, dayEnd.AddMinutes(2), At(60));
Equal(0, chartBuffer.Count, "empty view clears previous samples");
for (int second = 0; second <= 600; second++)
    history.Record(new(historyStart.AddSeconds(second), 800, 51, 42), out _);
Equal(61, history.View(historyStart.AddMinutes(10), TimeSpan.FromMinutes(1)).Length, "short history keeps per-second readings");
Equal(61, history.Archive().Length, "history archives one sample every ten seconds");
Equal(331, history.View(historyStart.AddMinutes(10), TimeSpan.FromHours(24)).Length,
    "a long view joins retained and detailed samples without duplication");
var restoredHistory = new CoolingHistory();
restoredHistory.Load(history.Archive(), historyStart.AddMinutes(10));
Equal(61, restoredHistory.Archive().Length, "history survives restart");
restoredHistory.Load(history.Archive(), historyStart.AddMinutes(10));
Equal(61, restoredHistory.Archive().Length, "loading replaces the prior archive");
Equal(historyStart.AddMinutes(10), restoredHistory.View(historyStart.AddMinutes(10), At(60))[^1].At,
    "the most recent persisted point is included in the view");
restoredHistory.Record(new(historyStart.AddSeconds(525), 900, 54, 40), out bool restoredArchiveChanged);
Equal(true, restoredArchiveChanged, "a clock correction before the first live sample marks restored history dirty");
Equal(historyStart.AddSeconds(520), restoredHistory.Archive()[^1].At, "discard future restored samples");
restoredHistory.Record(new(historyStart.AddSeconds(530), 900, 54, 40), out _);
Equal(900, restoredHistory.Archive()[^1].Rpm, "archive new readings on the corrected timeline");
Equal(null, CoolingHistory.Nearest([], historyStart), "no nearest point in an empty history");
var archive = history.Archive();
Equal(archive[0], CoolingHistory.Nearest(archive, historyStart.AddSeconds(-5)), "nearest sample before history");
Equal(archive[1], CoolingHistory.Nearest(archive, historyStart.AddSeconds(15)), "nearest sample favours the earlier point on a tie");
Equal(archive[2], CoolingHistory.Nearest(archive, historyStart.AddSeconds(16)), "nearest sample after the cursor");
Equal(archive[^1], CoolingHistory.Nearest(archive, historyStart.AddSeconds(605)), "nearest sample after history");
Equal(false, history.Record(new(historyStart.AddSeconds(550), 900, 54, 40), out bool archiveChanged),
    "a clock correction respects the sample interval");
Equal(true, archiveChanged, "the corrected archive needs to be saved");
Equal(56, history.Archive().Length, "clock correction preserves history before the corrected time");
Equal(true, history.Record(new(historyStart.AddSeconds(551), 900, 54, 40), out _), "recording resumes after the clock correction");
Equal(historyStart.AddSeconds(551), history.View(historyStart.AddSeconds(551), TimeSpan.FromHours(24))[^1].At,
    "future samples are removed when the clock moves back");
restoredHistory.Record(new(historyStart.AddDays(2), null, null, null), out _);
Equal(1, restoredHistory.Archive().Length, "history discards samples older than a day");
Equal(false, new StatsOverlaySettings().Enabled, "stats overlay is opt-in");

Equal(false, PresentMonCsv.TryReadHeader("Application,ProcessID,SwapChainAddress,FrameTime", out _),
    "a PresentMon header needs displayed time");
Equal(true, PresentMonCsv.TryReadHeader("Application,ProcessID,SwapChainAddress,PresentRuntime,DisplayedTime,AnimationError", out var csv),
    "recognise a PresentMon v2 header");
Equal(true, csv.TryReadFrame("Game, Deluxe.exe,321,0x1FE,DXGI,16.5,NA", 321, out ulong chain, out double interval),
    "read a foreground frame with a comma in the application name");
Equal(0x1FEUL, chain, "parse the numeric swap chain address");
Equal(16.5, interval, "parse displayed time with invariant culture");
Equal(false, csv.TryReadFrame("Game.exe,321,0x1FE,DXGI,16.5,NA", 123, out _, out _), "ignore background frames");
Equal(false, csv.TryReadFrame("Game.exe,321,0x1FE,DXGI,NA,NA", 321, out _, out _), "ignore frames that were not displayed");
Equal(false, csv.TryReadFrame("Game.exe,321,0x1FE,DXGI,2501,NA", 321, out _, out _), "ignore implausible frame intervals");
Equal(false, csv.TryReadFrame("Game.exe,321,0x1FE,DXGI,16.5", 321, out _, out _), "reject a truncated frame");

string settingsCheckDirectory = Directory.CreateTempSubdirectory("Llano-check-").FullName;
string testSettings = Path.Combine(settingsCheckDirectory, "settings.json");
try
{
    var store = new SettingsStore(testSettings, limits);
    Equal("Balanced", store.Load().SelectedProfile, "default settings");
    Equal(false, store.Load().PowerOffAtShutdown, "cooler shutdown behavior is opt-in");
    File.WriteAllText(testSettings, """{"PowerOffAtShutdown":false,"PowerOffAtShutdown":true}""");
    Throws<System.Text.Json.JsonException>(() => store.Load(), "reject conflicting duplicate settings");
    File.WriteAllText(testSettings, """{"Version":1,"Profiles":[{"Name":"Legacy"}],"SelectedProfile":"Legacy","ManualRpm":1400,"RequestAdministratorOnLaunch":true}""");
    var legacy = store.Load();
    Equal("Legacy", legacy.SelectedProfile, "preserve the saved legacy profile");
    Equal("Legacy", legacy.GetSignInProfile().Name, "older settings resume the selected saved profile");
    Equal(1400, legacy.ManualRpm, "preserve legacy cooling preferences");
    Equal(AppTheme.EmberRed, legacy.Theme, "legacy settings use the default theme");
    Equal(true, legacy.CloseToTray, "legacy settings preserve close-to-tray");
    foreach (var theme in Enum.GetValues<AppTheme>())
    {
        store.Save(legacy with { Theme = theme, CloseToTray = false });
        var restored = store.Load();
        Equal(theme, restored.Theme, "persist each app theme");
        Equal(false, restored.CloseToTray, "persist close-to-tray preference");
    }
    Equal(false, File.ReadAllText(testSettings).Contains("RequestAdministratorOnLaunch", StringComparison.Ordinal),
        "ignore the retired permission setting while preserving other preferences");
    Equal(true, legacy is { AppRules.Length: 0, BatteryChoice: null, Shortcuts.Length: 0, NoiseLimit.Enabled: false,
        LightingFollowsTemperature: false, OnExit.Action: ExitAction.KeepSpeed }, "older settings keep their behaviour");
    store.Save(legacy with
    {
        AppRules = [new("game.exe", new(CoolingMode.Boost))], BatteryChoice = new(Profile: "Legacy"),
        Shortcuts = [new(ShortcutAction.Boost, 3, 0x42)], OnExit = new() { Action = ExitAction.SetSpeed, Rpm = 700 },
        NoiseLimit = new() { Enabled = true, Scheduled = true }, LastUpdateCheck = DateTimeOffset.UnixEpoch
    });
    var automated = store.Load();
    Equal(new AppRule("game.exe", new(CoolingMode.Boost)), automated.AppRules[0], "save program rules");
    Equal(new CoolingChoice(Profile: "Legacy"), automated.BatteryChoice, "save the battery choice");
    Equal(new Shortcut(ShortcutAction.Boost, 3, 0x42), automated.Shortcuts[0], "save shortcuts");
    Equal(700, automated.OnExit.Rpm, "save the exit speed");
    Throws<InvalidDataException>(() => store.Save(legacy with { AppRules = [new(@"C:\Games\game.exe", new(CoolingMode.Boost))] }), "store program names, not paths");
    Throws<InvalidDataException>(() => store.Save(legacy with { Shortcuts = [new(ShortcutAction.Boost, 4, 0x42)] }), "shortcuts need Ctrl or Alt");
    var lighting = new Lighting(true, LightingEffect.Breathing, "#123456", 60);
    store.Save(new AppSettings { Profiles = [separate with { Name = "Gaming", Lighting = lighting }], SelectedProfile = "Gaming", ResumeAtSignIn = true });
    var loaded = store.Load();
    Equal("Gaming", loaded.SelectedProfile, "persist selection");
    Equal("cpu", loaded.Profiles[0].CpuSensor, "persist sensor identifier");
    Equal(lighting, loaded.Profiles[0].Lighting, "persist lighting");
    Equal(true, loaded.ResumeAtSignIn, "persist sign-in selection");
    var appliedDraft = separate with { Name = "Applied draft", MaximumRpm = 2100, CpuCurve = [new(30, 800), new(65, 2100)] };
    store.Save(loaded with { LastCustomProfile = appliedDraft });
    var resumed = store.Load().GetSignInProfile();
    Equal(appliedDraft.Name, resumed.Name, "resume a draft independently of the selected saved profile");
    Equal(2100, resumed.MaximumRpm, "resume the applied custom limits");
    Equal(true, appliedDraft.CpuCurve.SequenceEqual(resumed.CpuCurve), "resume the applied curve points");
    Equal(appliedDraft.GpuSensor, resumed.GpuSensor, "resume the applied sensor selection");
    Throws<InvalidDataException>(() => store.Save(loaded with { LastCustomProfile = appliedDraft with { GpuSensor = null } }),
        "reject a resume snapshot missing a required sensor");
    var newLight = new Lighting(true, LightingEffect.ColorChase, V12UltraStatus.Palette[0], 40, 3);
    store.Save(loaded with { LastCoolingMode = CoolingMode.Manual, ManualRpm = 1400, LastLighting = newLight, PowerOffAtShutdown = true,
        LightingPresets = [new("Evening", newLight)] });
    var updated = store.Load();
    Equal(CoolingMode.Manual, updated.LastCoolingMode, "persist last cooling mode");
    Equal(1400, updated.GetSignInProfile().FixedRpm, "resume the applied manual RPM");
    Equal(1400, updated.ManualRpm, "persist selected manual speed");
    Equal(true, updated.PowerOffAtShutdown, "persist cooler shutdown preference");
    Equal(newLight, updated.LastLighting, "persist last lighting look");
    Equal(new LightingPreset("Evening", newLight), updated.LightingPresets.Single(), "persist a custom lighting preset");
    store.Save(new());
    Equal("Balanced", store.Load().SelectedProfile, "atomically replace settings");
    const string unreadable = """{"Version":2,"SelectedProfile":"Keep my old settings"}""";
    File.WriteAllText(testSettings, unreadable);
    Throws<InvalidDataException>(() => store.Load(), "reject unsupported settings versions");
    store.Save(new());
    Equal(unreadable, File.ReadAllText(Directory.GetFiles(settingsCheckDirectory, "settings-recovery-*.json").Single()),
        "preserve unreadable settings before the first save");
    store.Save(new() { ManualRpm = 1800 });
    Equal(1, Directory.GetFiles(settingsCheckDirectory, "settings-recovery-*.json").Length,
        "a normal save does not create another recovery copy");
    Equal(1800, store.Load().ManualRpm, "settings work after recovery");
    await CheckSettingsWriter(store);
    using (var oversized = File.Open(testSettings, FileMode.Create)) oversized.SetLength(4 * 1024 * 1024 + 1);
    Throws<IOException>(() => store.Load(), "bound the settings file size before deserialising");
    store.Save(new());
    Equal(true, Directory.GetFiles(settingsCheckDirectory, "settings-recovery-*.json").Any(p => new FileInfo(p).Length > 4 * 1024 * 1024),
        "preserve oversized settings for recovery");

    string historyFile = Path.Combine(settingsCheckDirectory, AppDataFiles.HistoryName);
    Equal(0, CoolingHistoryFile.Read(historyFile).Length, "missing history is empty");
    CoolingSample[] points = [new(historyStart, 0, null, 48), new(historyStart.AddSeconds(10), 1200, 55, null)];
    CoolingHistoryFile.Write(historyFile, points);
    Equal(true, points.SequenceEqual(CoolingHistoryFile.Read(historyFile)), "round-trip the version 1 history format");
    CoolingHistoryFile.Write(historyFile, []);
    Equal(0, CoolingHistoryFile.Read(historyFile).Length, "an empty archive replaces older persisted data");
    File.WriteAllBytes(historyFile, [1, 0, 0, 0, 1]);
    Equal(0, CoolingHistoryFile.Read(historyFile).Length, "ignore a truncated history file");
}
finally { AppDataFiles.RemoveSettings(settingsCheckDirectory); }

string settingsDirectory = Path.Combine(Path.GetTempPath(), $"Llano-uninstall-check-{Guid.NewGuid():N}");
Directory.CreateDirectory(settingsDirectory);
string config = Path.Combine(settingsDirectory, "settings.json");
string savedHistory = Path.Combine(settingsDirectory, AppDataFiles.HistoryName);
string crashReport = Path.Combine(settingsDirectory, AppDataFiles.CrashReportName);
string temporaryConfig = Path.Combine(settingsDirectory, $"{Guid.NewGuid():N}.tmp");
string retainedFile = Path.Combine(settingsDirectory, "notes.tmp");
try
{
    File.WriteAllText(config, "{}");
    File.WriteAllText(savedHistory, "saved readings");
    File.WriteAllText(crashReport, "crash");
    File.WriteAllText(temporaryConfig, "{}");
    File.WriteAllText(retainedFile, "keep this");
    AppDataFiles.RemoveSettings(settingsDirectory);
    Equal(false, File.Exists(config), "uninstall removes the saved settings");
    Equal(false, File.Exists(savedHistory), "uninstall removes the saved cooling history");
    Equal(false, File.Exists(crashReport), "uninstall removes the crash report");
    Equal(false, File.Exists(temporaryConfig), "uninstall removes interrupted settings writes");
    Equal(true, File.Exists(retainedFile), "uninstall preserves files it did not create");
    File.Delete(retainedFile);
    AppDataFiles.RemoveSettings(settingsDirectory);
    Equal(false, Directory.Exists(settingsDirectory), "uninstall removes the empty app data folder");
    AppDataFiles.RemoveSettings(settingsDirectory);
}
finally
{
    if (Directory.Exists(settingsDirectory))
    {
        File.Delete(config);
        File.Delete(savedHistory);
        File.Delete(crashReport);
        File.Delete(temporaryConfig);
        File.Delete(retainedFile);
        Directory.Delete(settingsDirectory);
    }
}

Console.WriteLine("All fan-control, USB protocol, settings, history and FPS parsing checks passed.");
return 0;

static async Task CheckSettingsWriter(SettingsStore store)
{
    var timeout = TimeSpan.FromSeconds(5);
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var release = new ManualResetEventSlim();
    int writes = 0;
    var writer = new SettingsWriter(snapshot =>
    {
        if (Interlocked.Increment(ref writes) == 1)
        {
            started.SetResult();
            if (!release.Wait(timeout)) throw new TimeoutException("Settings writer stalled.");
            throw new IOException("The first write failed.");
        }
        store.Save(snapshot);
    });

    // Block the first save so this check does not depend on disk speed or thread scheduling.
    var settings = new AppSettings { Theme = AppTheme.IceBlue, CloseToTray = false };
    var batch = writer.Enqueue(settings);
    try
    {
        await started.Task.WaitAsync(timeout);
        for (int i = 0; i < 100; i++)
        {
            settings = settings with { ManualRpm = 1000 + i % 10 * 100 };
            Equal(batch, writer.Enqueue(settings), "rapid changes share one completion");
        }
        Equal(1, Volatile.Read(ref writes), "only one settings write in progress");
        Equal(false, batch.IsCompleted, "pending edits keep the batch open");
    }
    finally { release.Set(); }
    Equal<Exception?>(null, await batch.WaitAsync(timeout), "latest snapshot recovers the failed write");
    Equal(2, writes, "a burst needs only one follow-up write");
    var restored = store.Load();
    Equal(settings.ManualRpm, restored.ManualRpm, "latest edit wins");
    Equal(settings.Theme, restored.Theme, "preserve earlier theme edit");
    Equal(settings.CloseToTray, restored.CloseToTray, "preserve earlier tray edit");

    var failure = await writer.Enqueue(settings with { ManualRpm = -1 }).WaitAsync(timeout);
    Equal(true, failure is InvalidDataException, "report failure of the latest snapshot");
    Equal(settings.ManualRpm, store.Load().ManualRpm, "failed save preserves last good file");
    Equal<Exception?>(null, await writer.Enqueue(new()).WaitAsync(timeout), "restart after a failed batch");
    Equal(1200, store.Load().ManualRpm, "retry commits to disk");
}

static TimeSpan At(int seconds) => TimeSpan.FromSeconds(seconds);

static Dictionary<string, Temperature> Readings(int seconds, double? cpu, double? gpu, bool automatic = false)
{
    var readings = new Dictionary<string, Temperature>();
    if (cpu is { } c) readings.Add(automatic ? CoolingPresets.CpuInput : "cpu", new(c, At(seconds)));
    if (gpu is { } g) readings.Add(automatic ? CoolingPresets.GpuInput : "gpu", new(g, At(seconds)));
    return readings;
}

static TimeSpan Sec(double seconds) => TimeSpan.FromSeconds(seconds);

static void CheckAutomation()
{
    var boost = new CoolingChoice(CoolingMode.Boost);
    var curve = new CoolingChoice(Profile: "Night");
    var quiet = new CoolingChoice(CoolingMode.Quiet);
    AppRule[] rules = [new("Game.exe", boost), new("editor.exe", curve)];
    var running = new Dictionary<uint, string> { [1] = "game.EXE", [2] = "editor.exe", [3] = "browser.exe" };
    int lookups = 0;
    string? NameOf(uint id)
    {
        lookups++;
        return running.GetValueOrDefault(id);
    }
    var automation = new CoolingAutomation();
    CoolingChoice? Step(double seconds, uint foreground, bool battery = false) =>
        automation.Evaluate(Sec(seconds), rules, quiet, battery, foreground, NameOf);

    Equal<CoolingChoice?>(null, Step(0, 3), "no rule for other programs");
    Step(1, 3);
    Equal(1, lookups, "look up an unmatched window once");
    Equal(quiet, Step(2, 3, battery: true), "battery choice");
    Equal(boost, Step(3, 1, battery: true), "a game beats the battery choice");
    Equal(boost, Step(4, 3), "keep the game's cooling behind another window");
    Equal(curve, Step(5, 2), "another matching program takes over");
    Equal(boost, Step(6, 1), "return to the first program");
    running.Remove(1);
    Equal(boost, Step(7, 3), "wait after a game closes");
    Equal(boost, Step(14, 3), "keep waiting for a restart");
    Equal<CoolingChoice?>(null, Step(15, 3), "go back after the game closed");
    running[4] = "game.exe";
    Equal(boost, Step(16, 4), "match a restarted game");
    rules = [];
    Equal<CoolingChoice?>(null, Step(17, 4), "removed rules end at once");
    rules = [new("browser.exe", boost)];
    Step(18, 4);
    running[4] = "browser.exe";
    automation.RulesChanged();
    Equal(boost, Step(19, 4), "a new rule matches the window already in front");

    rules = [new("game.exe", curve)];
    running[5] = "game.exe";
    Equal(curve, Step(20, 5), "a rule can use a curve");
    automation.Dismiss(curve);
    Equal<CoolingChoice?>(null, Step(21, 5), "keep the user's own choice while the game runs");
    automation.RenameProfile("Night", "Late");
    rules = [new("game.exe", new(Profile: "Late"))];
    Equal<CoolingChoice?>(null, Step(22, 5), "renaming a curve doesn't undo the user's choice");
    Equal<CoolingChoice?>(null, Step(23, 5, battery: true), "a dismissed game still comes before the battery choice");
    rules = [];
    Step(24, 5);
    rules = [new("game.exe", new(Profile: "Late"))];
    automation.RulesChanged();
    Equal(new CoolingChoice(Profile: "Late"), Step(25, 5), "a rule that was removed and added again applies");
    automation.Dismiss(new(Profile: "Late"));
    running.Remove(5);
    Step(26, 3);
    Step(34, 3);
    running[6] = "game.exe";
    Equal(new CoolingChoice(Profile: "Late"), Step(35, 6), "the next session of the game uses its rule again");
}

static void CheckNoiseLimit()
{
    var settings = new NoiseLimitSettings { Enabled = true, MaximumRpm = 1200 };
    var night = settings with { Scheduled = true };
    Equal(true, night.AppliesAt(23) && night.AppliesAt(6) && !night.AppliesAt(7) && !night.AppliesAt(21), "overnight hours");
    var day = night with { FromHour = 9, ToHour = 17 };
    Equal(true, day.AppliesAt(9) && !day.AppliesAt(17) && !day.AppliesAt(3), "daytime hours");
    Equal(false, new NoiseLimitSettings().AppliesAt(1), "limit is off by default");

    var limiter = new NoiseLimiter();
    var fast = new FanDecision(FanState.Smart, 2400, null);
    int? Step(double seconds, double? cpu, FanDecision? decision = null) =>
        limiter.Apply(decision ?? fast, settings, 0, Sec(seconds), cpu, 60).TargetRpm;
    Equal<int?>(1200, Step(0, 80), "cap a fast curve");
    Equal<int?>(900, Step(1, 80, fast with { TargetRpm = 900 }), "leave slower speeds alone");
    Equal<int?>(2400, Step(2, 80, fast with { State = FanState.Fixed }), "leave fixed speeds alone");
    Equal<int?>(2400, Step(3, 80, fast with { State = FanState.SensorFallback }), "never cap a lost sensor");
    Equal<int?>(2400, Step(4, null), "never cap without a CPU reading");
    Equal<int?>(1200, Step(5, 93), "ignore a short spike");
    Equal<int?>(2400, Step(9, 93), "lift the cap when it stays hot");
    Equal<int?>(2400, Step(10, 88), "stay lifted near the limit");
    Equal<int?>(2400, Step(11, 80), "stay lifted while cooling down");
    Equal<int?>(1200, Step(41, 80), "cap again once cool");
    Equal<int?>(2400, Step(42, 80, fast with { Motion = FanMotion.HighTemperature }), "lift at once for critical heat");
}

static void CheckTemperatureFeatures()
{
    var alert = new TemperatureAlert();
    var settings = new TemperatureAlertSettings();
    Equal<string?>(null, alert.Update(Sec(0), settings, 96, 60), "wait before an alert");
    Equal<string?>(null, alert.Update(Sec(20), settings, 90, 60), "cooling down restarts the wait");
    Equal<string?>(null, alert.Update(Sec(31), settings, 96, 60), "count from the new start");
    Equal(true, alert.Update(Sec(61), settings, 97, 60)?.Contains("CPU"), "alert after thirty hot seconds");
    Equal<string?>(null, alert.Update(Sec(120), settings, 97, 95), "no repeat within fifteen minutes");
    Equal(true, alert.Update(Sec(961), settings, 97, 95)?.Contains("GPU"), "repeat later");
    Equal<string?>(null, new TemperatureAlert().Update(Sec(0), settings, null, null), "no alert without readings");

    var lights = new TemperatureLighting();
    Equal<HeatLevel?>(HeatLevel.Cool, lights.Update(Sec(0), 50, 45), "first colour");
    Equal<HeatLevel?>(null, lights.Update(Sec(1), 50, 45), "wait before retrying");
    lights.Confirm(HeatLevel.Cool);
    Equal<HeatLevel?>(null, lights.Update(Sec(10), 70, 45), "limit how often the lights change");
    Equal<HeatLevel?>(HeatLevel.Warm, lights.Update(Sec(31), 70, 45), "warm");
    lights.Confirm(HeatLevel.Warm);
    Equal<HeatLevel?>(null, lights.Update(Sec(70), 62, 45), "hold near a boundary");
    Equal<HeatLevel?>(HeatLevel.Cool, lights.Update(Sec(80), 58, 45), "cool again");
    Equal<HeatLevel?>(HeatLevel.Hot, lights.Update(Sec(120), null, 80), "use the GPU alone");
    Equal<HeatLevel?>(null, lights.Update(Sec(200), null, null), "no change without readings");
}

static void CheckCoolingTest()
{
    static CoolingTestResult Run(Func<int, double, double?> cpu, double gpu = 65)
    {
        var test = new CoolingTest(TimeSpan.Zero);
        for (int second = 1; second < 700; second++)
            if (test.Update(Sec(second), cpu(test.Rpm, second), gpu) is { } result) return result;
        throw new Exception("The cooling test never finished");
    }
    var normal = Run((rpm, _) => rpm >= 1500 ? 76 : rpm >= 1100 ? 81 : 88);
    Equal<int?>(1500, normal.RecommendedRpm, "slowest speed that cools as well");
    Equal(5, normal.Steps.Length, "report each speed once");
    Equal<int?>(null, Run((_, second) => 65 + second / 30).RecommendedRpm, "reject a changing load");
    Equal<int?>(null, Run((_, _) => 45, gpu: 40).RecommendedRpm, "reject an idle laptop");
    Equal<int?>(null, Run((_, _) => 95).RecommendedRpm, "reject a CPU at its limit");
    Equal<int?>(1500, Run((rpm, _) => rpm >= 1500 ? 80 : 99).RecommendedRpm, "stop before slower speeds overheat");
    Equal<int?>(null, Run((_, second) => second > 100 ? null : 70).RecommendedRpm, "stop when the sensor is lost");
    Equal<int?>(2400, Run((rpm, _) => rpm == 2400 ? 70 : 80).RecommendedRpm, "keep the fastest speed when it is needed");
}

static void CheckProfileExchange()
{
    var limits = V12UltraStatus.SpeedRange;
    var source = new AppSettings
    {
        Profiles = [new() { Name = "Balanced" }, new() { Name = "Night", MaximumRpm = 1200 }],
        LightingPresets = [new("Desk", new(Color: V12UltraStatus.Palette[1]))],
        AppRules = [new("private-game.exe", new(CoolingMode.Boost))]
    };
    byte[] file = ProfileExchange.Write(source);
    Equal(false, System.Text.Encoding.UTF8.GetString(file).Contains("private-game"), "never export program names");
    AppSettings Import(AppSettings into, byte[] bytes, out int curves, out int lights)
    {
        using var stream = new MemoryStream(bytes);
        return ProfileExchange.Merge(into, stream, limits, out curves, out lights);
    }
    var target = new AppSettings { Profiles = [new(), new() { Name = "night", MaximumRpm = 2000 }] };
    var merged = Import(target, file, out int added, out int looks);
    Equal((1, 1), (added, looks), "add only what is new");
    Equal("Night (2)", merged.Profiles[^1].Name, "keep both profiles when names match");
    Equal(2000, merged.Profiles[1].MaximumRpm, "never replace an existing profile");
    Import(merged, file, out added, out looks);
    Equal((0, 0), (added, looks), "importing twice adds nothing");
    foreach (string bad in new[] { "{}", "[]", "not json", "{\"Format\":\"other\",\"Version\":1,\"Profiles\":[],\"LightingPresets\":[]}" })
        Throws<InvalidDataException>(() => Import(target, System.Text.Encoding.UTF8.GetBytes(bad), out _, out _), "reject other files");
    byte[] unsafeSpeed = ProfileExchange.Write(source with { Profiles = [new() { MaximumRpm = 9000 }] });
    Throws<InvalidDataException>(() => Import(target, unsafeSpeed, out _, out _), "reject an impossible speed");
}
