using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Llano.Core;

namespace Llano.App;

public partial class MainWindow
{
    private TelemetryClient telemetry = null!;
    private bool helperEnabled;
    private bool schedulerBusy;
    private bool UseTelemetryHelper => helperEnabled && !runningAsAdministrator && !simulate;
    private bool WantsFps => !simulate && settings.StatsOverlay.Enabled && settings.StatsOverlay.Metrics.HasFlag(StatsMetrics.Fps);

    private void SetSchedulerBusy(bool busy)
    {
        // Both dialogs modify scheduled tasks. Keep these operations ordered while the dashboard stays live.
        schedulerBusy = busy;
        bool enabled = StartupRegistration.IsInstalled && !busy;
        StartAtSignIn.IsEnabled = TelemetrySetup.IsEnabled = enabled;
        ResumeAtSignIn.IsEnabled = enabled && StartAtSignIn.IsChecked == true;
        UpdateHelperStatus();
    }

    private void UpdateHelperStatus()
    {
        TelemetrySetup.Content = helperEnabled ? "Disable" : "Enable";
        System.Windows.Automation.AutomationProperties.SetName(TelemetrySetup,
            helperEnabled ? "Disable sensor and FPS access" : "Enable sensor and FPS access");
        TelemetryRow.Tag = !StartupRegistration.IsInstalled ? "Needs the installed (MSI) version of the app." :
            telemetry.Status ?? (helperEnabled ? "On. CPU temperature, CPU clock and FPS are read only when needed." :
                "Lets the app read CPU temperature, CPU clock and FPS. Windows asks for your approval once.");
        SensorAccessSettings.Visibility = VisibilityFor(StartupRegistration.IsInstalled && !runningAsAdministrator && !helperEnabled);
        CpuAccessHelp.Text = runningAsAdministrator || helperEnabled
            ? "CPU temperature depends on hardware and driver support. Check Settings → Diagnostics for your current sensor source."
            : StartupRegistration.IsInstalled ? "Enable sensor and FPS access in Settings to try reading the CPU temperature."
                : "Install the MSI to enable background CPU sensor access.";
    }

    private async void ConfigureTelemetry(object sender, RoutedEventArgs e)
    {
        if (schedulerBusy) return;
        SetSchedulerBusy(true);
        bool enable = !helperEnabled;
        try
        {
            bool enabled = await Task.Run(async () =>
            {
                await StartupRegistration.SetTelemetryAsync(enable);
                return StartupRegistration.TelemetryEnabled();
            });
            if (closing) return;
            helperEnabled = enabled;
            TelemetryNotice.Text = "";
            await ReadStartupStateAsync();
            if (!closing) Refresh();
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            TelemetryNotice.Text = "Administrator approval was cancelled.";
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            TelemetryNotice.Text = "Couldn’t change sensor and FPS access. Check that Windows Task Scheduler is running and that you have administrator rights.";
        }
        finally
        {
            if (!closing) SetSchedulerBusy(false);
        }
    }

    private void OpenSensorAccessSettings(object sender, RoutedEventArgs e)
    {
        Navigation.SelectedItem = SettingsPage;
        SettingsSections.SelectedItem = GeneralSection;
        TelemetrySetup.Focus();
        TelemetrySetup.BringIntoView();
    }

    private bool UpdateTelemetry(SensorSnapshot local, TimeSpan now)
    {
        var request = TelemetryRequest.None;
        if (UseTelemetryHelper)
        {
            bool localHasTemperature = local.TemperatureSensors.Any(r => r.Component == Component.Cpu &&
                TemperatureRank(r) < int.MaxValue && TemperatureIsFresh(r));
            var overlay = settings.StatsOverlay;
            bool needTemperature = DashboardVisible ||
                runningProfile is { Mode: not FanMode.Fixed } && controller.Enabled ||
                controller.Enabled && settings.TemperatureAlert.Enabled || settings.LightingFollowsTemperature ||
                overlay.Enabled && overlay.Metrics.HasFlag(StatsMetrics.CpuTemperature);
            bool needClock = overlay.Enabled && overlay.Metrics.HasFlag(StatsMetrics.CpuClock);
            bool needPower = overlay.Enabled && overlay.Metrics.HasFlag(StatsMetrics.CpuPower);
            bool missingProfileCpu = controller.Enabled && runningProfile is { Mode: FanMode.SharedCurve or FanMode.SeparateCurves } custom &&
                custom.ActiveSensors.Any(id => IsHardwareCpuSensor(id) &&
                    !local.TemperatureSensors.Any(r => r.Id == id && TemperatureIsFresh(r)));
            if (missingProfileCpu || needTemperature && !localHasTemperature ||
                needClock && ReadHardwareCpuClock(local.Readings) is null || needPower && ReadCpuPower(local.Readings) is null)
            {
                request |= TelemetryRequest.Cpu;
                if (!(DashboardVisible && Navigation.SelectedItem == SensorsPage) && !needClock && !needPower &&
                    !(overlay.Enabled && overlay.Metrics.HasFlag(StatsMetrics.CpuUsage)))
                    request |= TelemetryRequest.TemperaturesOnly;
            }
            if (WantsFps) request |= TelemetryRequest.Fps;
        }
        telemetry.Request(request);
        bool usingHelperReadings = false;
        if (request.HasFlag(TelemetryRequest.Cpu) && telemetry.Snapshot is { } sampled && sampled.ReceivedAt <= now)
        {
            var extra = sampled.Reply.Cpu
                .Where(r => r.SampledAt <= TimeSpan.FromSeconds(5) && (r.Unit != "°C" || r.Value is >= -40 and <= 150))
                .Select(r => r with { SampledAt = sampled.RequestedAt - r.SampledAt })
                .Where(IsFresh)
                .ToArray();
            if (extra.Length > 0)
            {
                var ids = extra.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
                readings = [.. readings.Where(r => !ids.Contains(r.Id)), ..extra];
                temperatureSensors = readings.Where(r => r.Unit == "°C").ToArray();
                usingHelperReadings = true;
            }
        }
        if (DashboardVisible && (Navigation.SelectedItem == SettingsPage || Navigation.SelectedItem == SensorsPage))
            UpdateHelperStatus();
        return usingHelperReadings;
    }

    private static bool IsHardwareCpuSensor(string id) =>
        id.StartsWith("lhm:/intelcpu/", StringComparison.Ordinal) ||
        id.StartsWith("lhm:/amdcpu/", StringComparison.Ordinal) ||
        id.StartsWith("lhm:/genericcpu/", StringComparison.Ordinal);
}
