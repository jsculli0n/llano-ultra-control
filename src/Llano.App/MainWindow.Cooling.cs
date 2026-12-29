using System.Windows;
using System.Windows.Controls;
using Llano.Core;

namespace Llano.App;

public partial class MainWindow
{
    private CoolingMode coolingMode = CoolingMode.Balanced;
    private bool hasUsableCpuTemperature;

    private void LoadCoolingChoice()
    {
        ManualSpeed.Value = settings.ManualRpm;
        ChoiceFor(settings.LastCoolingMode).IsChecked = true;
        ChangeManualSpeed(this, null!);
    }

    private RadioButton ChoiceFor(CoolingMode? mode) => mode switch
    {
        CoolingMode.Quiet => QuietChoice,
        CoolingMode.Boost => BoostChoice,
        CoolingMode.Manual => ManualChoice,
        _ => BalancedChoice
    };

    private void ApplyModeFromTray(CoolingMode mode)
    {
        if (closing || exitRequested || powerChanging) return;
        ChoiceFor(mode).IsChecked = true;
        if (IsCoolingChoiceApplied) return;
        bool ready = (simulate || CanControlCooler) && (mode == CoolingMode.Manual || hasUsableCpuTemperature);
        if (ready)
        {
            StartFan(this, null!);
            return;
        }
        // Leave the choice selected and show why it cannot start yet.
        Navigation.SelectedItem = OverviewPage;
        ShowDashboard();
    }

    private void ChooseCoolingMode(object sender, RoutedEventArgs e)
    {
        if (!initialized || sender is not RadioButton { Tag: string tag }) return;
        coolingMode = Enum.Parse<CoolingMode>(tag);
        ManualControls.Visibility = VisibilityFor(coolingMode == CoolingMode.Manual);
        CoolingModeRow.Header = coolingMode.ToString();
        CoolingModeRow.Tag = coolingMode switch
        {
            CoolingMode.Quiet => "Starts at 300 RPM and speeds up as heat builds.",
            CoolingMode.Balanced => "Speeds up when the CPU or GPU stays hot.",
            CoolingMode.Boost => "Keeps more air moving during long, heavy use.",
            _ => "Holds the speed you choose."
        };
        UpdateControlAvailability();
    }

    private void ChangeManualSpeed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!initialized) return;
        ManualSpeedLabel.Text = $"{ManualSpeed.Value:N0} RPM";
        UpdateCoolingActions();
    }

    private FanProfile CoolingProfile() => CoolingPresets.Create(coolingMode, (int)ManualSpeed.Value);

    private bool CanControlCooler => !simulate && coolerStatus is { Powered: true };
    private bool IsSameControlSession => controller.Enabled && (driveHardware || !CanControlCooler);
    private bool IsCoolingChoiceApplied => IsSameControlSession && activeCoolingMode == coolingMode &&
        (coolingMode != CoolingMode.Manual || runningProfile?.FixedRpm == (int)ManualSpeed.Value);

    private void UpdateCoolingActions()
    {
        bool applied = IsCoolingChoiceApplied;
        bool needsCpu = coolingMode != CoolingMode.Manual && !hasUsableCpuTemperature;
        bool waiting = driveHardware && (!CanControlCooler || lastDecision.TargetRpm is null);
        string selectionState = waiting ? "selected" : driveHardware ? "applied" : "previewing";
        string profileState = waiting ? "Waiting" : driveHardware ? "In use" : "Preview";
        string choice = coolingMode == CoolingMode.Manual ? "manual speed" : coolingMode.ToString();
        StartControl.Content = applied
            ? $"{coolingMode} {selectionState}"
            : CanControlCooler ? $"_Apply {choice}" : $"_Preview {choice}";
        StartControl.IsEnabled = !powerChanging && !applied && !needsCpu;
        CoolingCpuRequired.Visibility = VisibilityFor(needsCpu);
        CoolingSensorHelp.Content = simulate ? "Show simulation _inputs" : "Check _Sensors";
        AppliedModeLabel.Text = controller.Enabled && runningProfile is { } profile
            ? $"{profileState}: {profile.Name}{AutomationReason}"
            : "";

        bool customApplied = Navigation.SelectedItem == FanPage && IsCustomDraftApplied();
        CustomStart.Content = customApplied ? $"Profile {selectionState}" :
            CanControlCooler ? "_Apply profile" : "_Preview profile";
        CustomStart.IsEnabled = !powerChanging && !customApplied;
    }

    private void OpenCoolingSensorHelp(object sender, RoutedEventArgs e)
    {
        if (simulate)
        {
            SimulationInputs.IsExpanded = true;
            SimulationInputs.UpdateLayout();
            DemoSensorLoss.Focus();
            DemoSensorLoss.BringIntoView();
        }
        else ShowSensors();
    }

    private void StartFan(object sender, RoutedEventArgs e)
    {
        bool custom = ReferenceEquals(sender, CustomStart);
        if (powerChanging || (custom ? IsCustomDraftApplied() : IsCoolingChoiceApplied)) return;
        try
        {
            var next = custom ? ReadProfile(forPreview: true) : CoolingProfile();
            if (next.Mode == FanMode.Automatic && !hasUsableCpuTemperature)
            {
                ShowMessage("Automatic cooling needs a CPU temperature. Check Sensors or choose Manual.");
                return;
            }
            StartCooling(next, custom ? null : coolingMode, ProfilesList.SelectedItem as string ?? settings.SelectedProfile);
        }
        catch (ArgumentException error) { ShowMessage(error.Message); }
    }

    private void StartCooling(FanProfile next, CoolingMode? mode, string selectedProfile)
    {
        DismissAutomation();
        bool custom = mode is null;
        runningProfile = next;
        activeCoolingMode = mode;
        driveHardware = CanControlCooler;
        ResumeControl();
        int manualRpm = (int)ManualSpeed.Value;
        if (driveHardware && (custom || settings.LastCoolingMode != activeCoolingMode || settings.ManualRpm != manualRpm ||
            settings.SelectedProfile != selectedProfile))
            Persist(settings with
            {
                LastCoolingMode = activeCoolingMode,
                LastCustomProfile = custom ? next : null,
                ManualRpm = manualRpm,
                SelectedProfile = selectedProfile
            });
    }

    // Consumed synchronously by FanController.Update on the dispatcher.
    private readonly Dictionary<string, Temperature> inputs = new(StringComparer.Ordinal);

    private IReadOnlyDictionary<string, Temperature> CurrentTemperatures(SensorReading? cpu, SensorReading? gpu)
    {
        inputs.Clear();
        if (!controller.Enabled || runningProfile is not { Mode: not FanMode.Fixed } profile) return inputs;
        if (profile.Mode != FanMode.Automatic)
        {
            foreach (var reading in temperatureSensors)
                if (TemperatureIsFresh(reading)) inputs[reading.Id] = new(reading.Value!.Value, reading.SampledAt);
            return inputs;
        }

        if (cpu is { Value: double cpuValue }) inputs[CoolingPresets.CpuInput] = new(cpuValue, cpu.SampledAt) { Source = cpu.Id };
        if (gpu is { Value: double gpuValue }) inputs[CoolingPresets.GpuInput] = new(gpuValue, gpu.SampledAt) { Source = gpu.Id };
        return inputs;
    }

    private void UpdateCoolingDashboard(FanDecision decision)
    {
        int? actual = simulate ? decision.TargetRpm : coolerStatus is { Powered: true } status ? status.SettingRpm : null;
        SpeedLabel.Text = simulate ? "Simulated speed" : "Cooler speed setting";
        SpeedTile.Text = actual is { } rpm ? $"{rpm:N0}" : !simulate && coolerStatus is { Powered: false } ? "Off" : "—";
        TargetTile.Text = noiseLimiter.Limiting ? "Held down by the noise limit" : !simulate && decision.TargetRpm is { } target && actual != target ? $"Target {target:N0} RPM" : "";
        CoolingMotionLabel.Text = decision.Motion switch
        {
            FanMotion.RampingUp => "Increasing speed",
            FanMotion.Holding => "Holding speed",
            FanMotion.RampingDown => "Lowering speed",
            FanMotion.HighTemperature => "High-temperature response",
            FanMotion.Steady => $"{runningProfile?.Name} cooling active",
            _ => decision.State switch
            {
                FanState.SensorFallback => "Temperature input lost",
                FanState.WaitingForCooler => "Waiting for cooler",
                FanState.WaitingForSensors => "Waiting for temperature",
                FanState.StabilizingSensors => "Checking temperature readings",
                FanState.DialOverride => "Physical dial control",
                FanState.Fixed => "Fixed speed active",
                FanState.Smart => "Custom curve active",
                _ => "Cooling paused"
            }
        };
        CoolingMotionLabel.Foreground = (System.Windows.Media.Brush)FindResource(
            decision.State == FanState.SensorFallback || decision.Motion == FanMotion.HighTemperature ? "Warning" : "Accent");
        SpeedGauge.ShowSpeed(actual);
    }
}
