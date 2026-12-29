using System.Windows;
using System.Windows.Controls;
using Llano.Core;

namespace Llano.App;

public partial class MainWindow
{
    private readonly Dictionary<StatsMetrics, CheckBox> overlayChoices = new();
    private StatsOverlayWindow? statsOverlay;
    private bool loadingOverlay;
    private readonly FpsCapture fpsCapture = new();
    private readonly WindowsCpuClock windowsCpuClock = new();

    private void InitializeOverlayPreferences()
    {
        OverlayOpacity.ItemsSource = new[] { 0, 25, 40, 55, 70, 85, 100 };
        foreach (var field in StatsOverlayWindow.Fields.OrderBy(f => f.Group switch { "GPU" => 0, "CPU" => 1, _ => 2 }))
        {
            var choice = new CheckBox { Content = field.Option, Margin = new Thickness(0, 0, 10, 7) };
            choice.Click += SaveOverlay;
            overlayChoices.Add(field.Metric, choice);
            OverlayFields.Children.Add(choice);
        }
        SetOverlayPreferences();
    }

    private void SetOverlayPreferences()
    {
        loadingOverlay = true;
        var options = settings.StatsOverlay;
        OverlayEnabled.IsChecked = options.Enabled;
        OverlayPosition.SelectedIndex = (int)options.Position;
        OverlaySize.SelectedIndex = (int)options.Size;
        OverlayLayout.SelectedIndex = options.Vertical ? 1 : 0;
        OverlayOpacity.SelectedItem = options.BackgroundOpacity;
        OverlayFollowTheme.IsChecked = options.FollowTheme;
        OverlayBorder.IsChecked = options.ShowBorder;
        foreach (var (metric, choice) in overlayChoices) choice.IsChecked = options.Metrics.HasFlag(metric);
        UpdateOverlayStatus(options);
        loadingOverlay = false;
    }

    private void UpdateOverlayStatus(StatsOverlaySettings options)
    {
        bool empty = options.Metrics == StatsMetrics.None;
        overlayMenu.Text = empty ? "Choose desktop stats…" : options.Enabled ? "Hide desktop stats" : "Show desktop stats";
        OverlayStatus.Text = options.Enabled && empty ? "Choose at least one reading below." : "";
    }

    private void ToggleOverlayFromTray()
    {
        if (closing || exitRequested) return;
        var options = settings.StatsOverlay;
        if (options.Metrics == StatsMetrics.None)
        {
            ShowDashboard();
            Navigation.SelectedItem = SettingsPage;
            SettingsSections.SelectedItem = OverlaySection;
            OverlayEnabled.Focus();
            OverlayEnabled.BringIntoView();
            return;
        }
        Persist(settings with { StatsOverlay = options with { Enabled = !options.Enabled } });
        SetOverlayPreferences();
        Refresh();
    }

    private void SaveOverlay(object sender, RoutedEventArgs e)
    {
        if (!initialized || loadingOverlay || overlayChoices.Count == 0) return;
        StatsMetrics metrics = StatsMetrics.None;
        foreach (var (metric, choice) in overlayChoices)
            if (choice.IsChecked == true) metrics |= metric;
        var options = new StatsOverlaySettings
        {
            Enabled = OverlayEnabled.IsChecked == true, Metrics = metrics,
            Position = (StatsPosition)OverlayPosition.SelectedIndex, Size = (StatsSize)OverlaySize.SelectedIndex,
            Vertical = OverlayLayout.SelectedIndex == 1,
            FollowTheme = OverlayFollowTheme.IsChecked == true, ShowBorder = OverlayBorder.IsChecked == true,
            BackgroundOpacity = OverlayOpacity.SelectedItem is int opacity ? opacity : settings.StatsOverlay.BackgroundOpacity
        };
        if (options == settings.StatsOverlay || !options.IsValid()) return;
        Persist(settings with { StatsOverlay = options });
        UpdateOverlayStatus(options);
        Refresh();
    }

    private void UpdateStatsOverlay(int? rpm, SensorReading? cpu, SensorReading? gpu)
    {
        var options = settings.StatsOverlay;
        bool captureFps = WantsFps;
        bool showCpuClock = options.Enabled && options.Metrics.HasFlag(StatsMetrics.CpuClock);
        double? hardwareCpuClock = showCpuClock ? ReadHardwareCpuClock(readings) : null;
        bool estimateCpuClock = showCpuClock && !simulate && hardwareCpuClock is null;
        if (!estimateCpuClock) _ = windowsCpuClock.StopAsync();
        fpsCapture.SetEnabled(captureFps && !UseTelemetryHelper);
        var helper = UseTelemetryHelper ? telemetry.Snapshot?.Reply : null;
        if (DashboardVisible && Navigation.SelectedItem == SettingsPage)
            FpsStatus.Text = !captureFps ? "" : UseTelemetryHelper ? helper?.FpsStatus ?? telemetry.Status ?? "Starting the telemetry helper…" :
                fpsCapture.Status ?? "FPS follows the foreground app.";
        if (!options.Enabled || options.Metrics == StatsMetrics.None)
        {
            if (statsOverlay?.IsVisible == true) statsOverlay.Hide();
            return;
        }
        statsOverlay ??= new();
        statsOverlay.Configure(options, settings.Theme);
        statsOverlay.SetReading(StatsMetrics.Fps, !captureFps ? null : UseTelemetryHelper ? helper?.Fps : fpsCapture.Read());
        statsOverlay.SetReading(StatsMetrics.CoolerRpm, rpm);
        statsOverlay.SetReading(StatsMetrics.CpuTemperature, cpu?.Value);
        statsOverlay.SetReading(StatsMetrics.GpuTemperature, gpu?.Value);

        if (options.Metrics.HasFlag(StatsMetrics.CpuUsage))
            statsOverlay.SetReading(StatsMetrics.CpuUsage, Find(Component.Cpu, "%", "CPU Total", cpu?.Hardware)?.Value);
        if (options.Metrics.HasFlag(StatsMetrics.MemoryUsage))
            statsOverlay.SetReading(StatsMetrics.MemoryUsage, Find(Component.Memory, "%", "Memory")?.Value);
        bool showGpuClock = options.Metrics.HasFlag(StatsMetrics.GpuClock);
        if (showGpuClock || options.Metrics.HasFlag(StatsMetrics.GpuUsage))
        {
            var gpuUsage = Find(Component.Gpu, "%", "GPU Core", gpu?.Hardware);
            statsOverlay.SetReading(StatsMetrics.GpuUsage, gpuUsage?.Value);
            if (showGpuClock)
                statsOverlay.SetReading(StatsMetrics.GpuClock, Find(Component.Gpu, "MHz", "GPU Core", gpu?.Hardware ?? gpuUsage?.Hardware)?.Value / 1000);
        }
        if (showCpuClock)
        {
            double? cpuClock = estimateCpuClock ? windowsCpuClock.ReadMhz() : hardwareCpuClock;
            statsOverlay.SetReading(StatsMetrics.CpuClock, cpuClock / 1000, estimated: estimateCpuClock);
        }
        if (options.Metrics.HasFlag(StatsMetrics.CpuPower)) statsOverlay.SetReading(StatsMetrics.CpuPower, ReadCpuPower(readings));
        if (options.Metrics.HasFlag(StatsMetrics.GpuPower))
            statsOverlay.SetReading(StatsMetrics.GpuPower, (Find(Component.Gpu, "W", "GPU Package", gpu?.Hardware) ??
                Find(Component.Gpu, "W", "GPU Core", gpu?.Hardware) ?? Find(Component.Gpu, "W", "GPU Power", gpu?.Hardware))?.Value);
        if (options.Metrics.HasFlag(StatsMetrics.GpuMemory))
            statsOverlay.SetReading(StatsMetrics.GpuMemory, FindMemory("GPU Memory Used") ?? FindMemory("D3D Dedicated Memory Used"));
        if (!statsOverlay.IsVisible) statsOverlay.Show();
        statsOverlay.Position();

        double? FindMemory(string name) => Find(Component.Gpu, "GB", name, gpu?.Hardware)?.Value ??
            Find(Component.Gpu, "MB", name, gpu?.Hardware)?.Value / 1024;

        SensorReading? Find(Component kind, string unit, string name, string? hardware = null)
        {
            SensorReading? best = null;
            int priority = int.MaxValue;
            foreach (var reading in readings)
            {
                if (reading.Component != kind || reading.Unit != unit || !reading.Value.HasValue ||
                    !reading.Name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                    hardware is not null && reading.Hardware != hardware || !IsFresh(reading)) continue;
                int rank = kind == Component.Gpu ? GraphicsPriority(reading) : 0;
                if (rank == 0) return reading;
                if (rank >= priority) continue;
                priority = rank;
                best = reading;
            }
            return best;
        }
    }

    private double? ReadCpuPower(SensorReading[] sensors)
    {
        foreach (var reading in sensors)
            if (reading is { Component: Component.Cpu, Unit: "W", Value: > 0, Name: "CPU Package" or "Package" } && IsFresh(reading))
                return reading.Value;
        return null;
    }

    private double? ReadHardwareCpuClock(SensorReading[] sensors)
    {
        double total = 0;
        int count = 0;
        foreach (var reading in sensors)
        {
            if (reading.Component != Component.Cpu || reading.Unit != "MHz" ||
                reading.Value is not > 0 || !IsFresh(reading)) continue;
            if (reading.Name.Equals("Core Average", StringComparison.OrdinalIgnoreCase) ||
                reading.Name.Equals("Average Core Clock", StringComparison.OrdinalIgnoreCase)) return reading.Value;
            if (!reading.Name.StartsWith("CPU Core", StringComparison.OrdinalIgnoreCase) &&
                !reading.Name.StartsWith("Core #", StringComparison.OrdinalIgnoreCase)) continue;
            total += reading.Value.Value;
            count++;
        }
        return count == 0 ? null : total / count;
    }
}
