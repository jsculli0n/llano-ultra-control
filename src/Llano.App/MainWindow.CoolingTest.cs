using System.Windows;
using Llano.Core;

namespace Llano.App;

public partial class MainWindow
{
    private static readonly FanProfile TestProfile = new() { Name = "Speed test", Mode = FanMode.Fixed, FixedRpm = 2400 };
    private CoolingTest? coolingTest;
    private (FanProfile Profile, CoolingMode? Mode) coolingBeforeTest;
    private int? testedSpeed;

    private void ToggleCoolingTest(object sender, RoutedEventArgs e)
    {
        if (coolingTest is not null)
        {
            EndCoolingTest(new(null, "Test stopped.", []));
            Refresh();
            return;
        }
        if (!CanControlCooler || !hasUsableCpuTemperature || !controller.Enabled || !driveHardware || powerChanging) return;
        coolingBeforeTest = ownCooling ?? (runningProfile!, activeCoolingMode);
        automaticChoice = null;
        ownCooling = null;
        testedSpeed = null;
        UseTestedSpeed.Visibility = Visibility.Collapsed;
        coolingTest = new(clock.Elapsed);
        runningProfile = TestProfile;
        activeCoolingMode = null;
        controller.Start(TestProfile);
        Refresh();
    }

    private FanDecision UpdateCoolingTest(FanDecision decision, TimeSpan now, double? cpu, double? gpu)
    {
        if (coolingTest is not { } test) return decision;
        if (!controller.Enabled || !ReferenceEquals(runningProfile, TestProfile) || decision.State != FanState.Fixed)
        {
            EndCoolingTest(new(null, "The test stopped because the cooling changed.", []));
            return decision;
        }
        if (test.Update(now, cpu, gpu) is { } result)
        {
            EndCoolingTest(result);
            return decision with { TargetRpm = null };
        }
        return decision with { TargetRpm = test.Rpm };
    }

    private void EndCoolingTest(CoolingTestResult result)
    {
        coolingTest = null;
        // Another mode may have replaced the test already.
        if (ReferenceEquals(runningProfile, TestProfile))
        {
            (runningProfile, activeCoolingMode) = coolingBeforeTest;
            if (controller.Enabled) controller.Start(runningProfile);
        }
        testedSpeed = result.RecommendedRpm;
        UseTestedSpeed.Content = $"Use {testedSpeed:N0} RPM";
        UseTestedSpeed.Visibility = VisibilityFor(testedSpeed is not null);
        CoolingTestStatus.Text = string.Join("\n", result.Steps
            .Select(step => $"{step.Rpm:N0} RPM  ·  CPU {step.Cpu:0}°C" + (step.Gpu is { } gpu ? $"  ·  GPU {gpu:0}°C" : ""))
            .Prepend(result.Summary));
        if (result.Steps.Length > 0) NotifyWhenHidden("The speed test has finished. " + result.Summary);
        UpdateCoolingTestControls();
    }

    private void UpdateCoolingTestControls()
    {
        CoolingTestButton.Content = coolingTest is null ? "Start test" : "Stop test";
        CoolingTestButton.IsEnabled = coolingTest is not null ||
            !powerChanging && CanControlCooler && driveHardware && controller.Enabled && hasUsableCpuTemperature;
        CoolingTestRow.Tag = coolingTest is null && !CoolingTestButton.IsEnabled
            ? "Finds the slowest speed that still cools well. Connect the cooler and apply a cooling mode first."
            : $"Finds the slowest speed that still cools well. Start a game or another steady load, then keep it running for about {CoolingTest.Duration.TotalMinutes:0} minutes.";
        if (coolingTest is { } test)
            CoolingTestStatus.Text = $"Step {test.Step} of {CoolingTest.StepCount}  ·  {test.Rpm:N0} RPM  ·  about {Math.Max(1, Math.Ceiling(test.Remaining(clock.Elapsed).TotalMinutes)):0} min left";
    }

    private void ApplyTestedSpeed(object sender, RoutedEventArgs e)
    {
        if (testedSpeed is not { } rpm || powerChanging) return;
        ManualSpeed.Value = rpm;
        ManualChoice.IsChecked = true;
        StartFan(StartControl, null!);
    }
}
