using Llano.Core;
using Forms = System.Windows.Forms;

namespace Llano.App;

public partial class MainWindow
{
    private readonly CoolingAutomation automation = new();
    private readonly NoiseLimiter noiseLimiter = new();
    private readonly TemperatureAlert temperatureAlert = new();
    private readonly TemperatureLighting temperatureLighting = new();
    private CoolingChoice? automaticChoice;
    private CoolingChoice? dismissedChoice;
    // What the user chose. A rule borrows the cooler and gives it back.
    private (FanProfile Profile, CoolingMode? Mode)? ownCooling;

    // Rules act only while cooling is running, so Pause and the cooler's dial always win.
    private void UpdateAutomation(TimeSpan now)
    {
        if (!controller.Enabled) ReturnOwnCooling();
        if (simulate || !controller.Enabled || !driveHardware || coolingTest is not null ||
            settings.AppRules.Length == 0 && settings.BatteryChoice is null && automaticChoice is null) return;

        bool onBattery = settings.BatteryChoice is not null &&
            Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Offline;
        var wanted = automation.Evaluate(now, settings.AppRules, settings.BatteryChoice, onBattery,
            settings.AppRules.Length == 0 ? 0 : ForegroundProgram.ProcessId(), ForegroundProgram.NameOf);
        if (wanted != dismissedChoice) dismissedChoice = null;
        else if (wanted is not null) return;
        if (wanted == automaticChoice) return;

        FanProfile next;
        CoolingMode? mode;
        if (wanted is null) (next, mode) = ownCooling!.Value;
        else
        {
            // Let sign-in cooling finish its sensor checks first.
            if (lastDecision.TargetRpm is null || Resolve(wanted) is not { } found) return;
            (next, mode) = (found, wanted.Mode);
        }
        if (next.Mode == FanMode.Automatic && !hasUsableCpuTemperature) return;
        ownCooling = wanted is null ? null : ownCooling ?? (runningProfile!, activeCoolingMode);
        automaticChoice = wanted;
        runningProfile = next;
        activeCoolingMode = mode;
        controller.Start(next);
    }

    private void ReturnOwnCooling()
    {
        if (ownCooling is not { } own) return;
        (runningProfile, activeCoolingMode) = own;
        ownCooling = null;
        automaticChoice = null;
    }

    // The user picked something themselves. Keep it until the rule would have ended.
    private void DismissAutomation()
    {
        if (automaticChoice is null) return;
        dismissedChoice = automaticChoice;
        automaticChoice = null;
        ownCooling = null;
    }

    private void ForgetAutomation()
    {
        automaticChoice = dismissedChoice = null;
        ownCooling = null;
        automation.Reset();
    }

    private string AutomationReason => automaticChoice is null ? "" :
        automation.ActiveProgram is { } program ? $" for {Path.GetFileNameWithoutExtension(program)}" : " on battery";

    private FanProfile? Resolve(CoolingChoice choice)
    {
        if (choice.Mode is { } mode) return CoolingPresets.Create(mode, settings.ManualRpm);
        var saved = settings.Profiles.FirstOrDefault(p => p.Name == choice.Profile);
        if (saved is null) return null;
        // A profile that never had sensors chosen uses the same defaults as the editor.
        string? cpu = PreferredTemperature(Component.Cpu)?.Id, gpu = PreferredTemperature(Component.Gpu)?.Id;
        if (saved.Mode == FanMode.SharedCurve && saved.SharedSensors.Length == 0)
            saved = saved with { SharedSensors = new[] { cpu, gpu }.OfType<string>().ToArray() };
        else if (saved.Mode == FanMode.SeparateCurves)
            saved = saved with { CpuSensor = saved.CpuSensor ?? cpu, GpuSensor = saved.GpuSensor ?? gpu };
        return saved.Validate(CoolerLimits, requireSensors: true) is null ? saved : null;
    }

    private void ApplyProfileFromTray(string name)
    {
        if (closing || exitRequested || powerChanging) return;
        if (CanControlCooler && Resolve(new(Profile: name)) is { } next)
        {
            StartCooling(next, null, settings.SelectedProfile);
            return;
        }
        Navigation.SelectedItem = FanPage;
        ProfilesList.SelectedItem = name;
        ShowDashboard();
    }

    private void FillModeMenu(Forms.ToolStripMenuItem modes)
    {
        int presets = modeMenus.Count;
        while (modes.DropDownItems.Count > presets)
        {
            var old = modes.DropDownItems[presets];
            modes.DropDownItems.RemoveAt(presets);
            old.Dispose();
        }
        modes.DropDownItems.Add(new Forms.ToolStripSeparator());
        modes.DropDownItems.Add(new Forms.ToolStripMenuItem("Custom curves") { Enabled = false });
        foreach (var profile in settings.Profiles)
        {
            string name = profile.Name;
            modes.DropDownItems.Add(new Forms.ToolStripMenuItem(name.Replace("&", "&&"), null, (_, _) => ApplyProfileFromTray(name))
            {
                Checked = controller.Enabled && activeCoolingMode is null && runningProfile?.Name == name
            });
        }
    }

    private void UpdateTemperatureFeatures(TimeSpan now, double? cpu, double? gpu)
    {
        if (simulate) return;
        if (temperatureAlert.Update(now, settings.TemperatureAlert, cpu, gpu) is { } alert)
        {
            if (DashboardVisible) ShowMessage(alert);
            else NotifyWhenHidden(alert);
        }
        // Lights that were switched off with the cooler's button stay off.
        if (!settings.LightingFollowsTemperature || pendingLighting is not null || lightingInFlight ||
            coolerStatus is not { Powered: true, LightingEnabled: true } status ||
            temperatureLighting.Update(now, cpu, gpu) is not { } level) return;
        var effect = settings.LastLighting?.Effect == LightingEffect.Breathing ? LightingEffect.Breathing : LightingEffect.SolidColor;
        var lighting = new Lighting(true, effect, TemperatureLighting.ColorFor(level), status.BrightnessPercent);
        if (LightingMatches(lighting, status))
        {
            temperatureLighting.Confirm(level);
            return;
        }
        pendingLighting = lighting;
        pendingHeat = level;
    }

    private void ToggleTemperatureLighting(object sender, System.Windows.RoutedEventArgs e)
    {
        bool follow = LightingFollowsTemperature.IsChecked == true;
        temperatureLighting.Reset();
        Persist(settings with { LightingFollowsTemperature = follow });
        if (!follow && CanControlCooler && settings.LastLighting is { } previous)
        {
            pendingLighting = previous;
            pendingHeat = null;
        }
        Refresh();
    }

    private void RunShortcut(ShortcutAction action)
    {
        if (closing || exitRequested || powerChanging) return;
        switch (action)
        {
            case ShortcutAction.PauseOrResume:
                if (controller.Enabled) PauseControl();
                else ResumeControl();
                break;
            case ShortcutAction.ToggleOverlay:
                if (settings.StatsOverlay.Metrics != StatsMetrics.None) ToggleOverlayFromTray();
                break;
            default:
                // Never bring the dashboard in front of a game.
                var mode = Enum.Parse<CoolingMode>(action.ToString());
                if ((simulate || CanControlCooler) && (mode == CoolingMode.Manual || hasUsableCpuTemperature)) ApplyModeFromTray(mode);
                else Notify($"Couldn’t switch to {mode}. " + (CanControlCooler ? "No CPU temperature is available." : "The cooler isn’t ready."));
                break;
        }
    }

    // Sends the speed or power choice while the app closes. The caller limits how long this can take.
    private Task ApplyExitChoiceAsync()
    {
        var choice = settings.OnExit;
        if (choice.Action == ExitAction.KeepSpeed || simulate || usbOperationStalled || cooler is not { } expected ||
            coolerStatus is not { Powered: true }) return Task.CompletedTask;
        return Task.Run(() =>
        {
            try
            {
                if (choice.Action == ExitAction.TurnOff) ChangeDevicePower(expected, false, () => true);
                else
                    lock (usbWriteGate)
                    {
                        // Leave the speed alone when the dial is in charge.
                        if (expected.ReadStatus(out _) is { Powered: true, SoftwareControl: true } status && status.SettingRpm != choice.Rpm)
                            expected.Apply(status, choice.Rpm, null, () => true);
                    }
            }
            catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or TimeoutException)
            {
                System.Diagnostics.Debug.WriteLine(error.Message);
            }
        });
    }
}
