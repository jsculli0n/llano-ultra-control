using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Llano.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Llano.App;

public partial class MainWindow : Window
{
    private static readonly SpeedLimits CoolerLimits = V12UltraStatus.SpeedRange;
    private static readonly IReadOnlyDictionary<string, Temperature> NoTemperatures =
        new Dictionary<string, Temperature>();
    private static readonly TimeSpan SuspendGap = TimeSpan.FromSeconds(10);
    private const string DemoCpuId = "demo:cpu";
    private const string DemoGpuId = "demo:gpu";

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly CancellationTokenSource lifetime = new();
    private readonly FanController controller = new(CoolerLimits);
    private readonly CoolerDiscovery coolerDiscovery = new();
    private readonly object usbWriteGate = new();
    private readonly bool runningAsAdministrator = StartupRegistration.IsElevated;
    private readonly SettingsWriter settingsWriter;
    private Task<Exception?> pendingSettingsSave = Task.FromResult<Exception?>(null);
    private readonly SensorMonitor monitor;
    private readonly Task monitorWorker;
    private Task startupSave = Task.CompletedTask;
    private Task? shutdownWorkers;
    private readonly DispatcherTimer timer;
    private readonly Forms.NotifyIcon tray;
    private readonly Forms.ToolStripMenuItem pauseMenu;
    private readonly Forms.ToolStripMenuItem resumeMenu;
    private readonly Forms.ToolStripMenuItem overlayMenu;
    private readonly Forms.ToolStripMenuItem updateMenu;
    private readonly Dictionary<CoolingMode, Forms.ToolStripMenuItem> modeMenus = new();
    private AppSettings settings;
    private FanProfile? runningProfile;
    private CoolingMode? activeCoolingMode;
    private FanDecision lastDecision;
    private string? controlledDevice;
    private bool driveHardware;
    private int controlGeneration;
    private Lighting? pendingLighting;
    private HeatLevel? pendingHeat;
    private Action? notificationAction;
    private SensorReading[] readings = [];
    private SensorReading[] temperatureSensors = [];
    private TimeSpan readingTime;
    private SensorRow[] displayedRows = [];
    private HidCooler? cooler;
    private V12UltraStatus? coolerStatus;
    private string hidSummary = "Checking for a V12 Ultra.";
    private string? usbReadFailure;
    private string? message;
    private bool initialized;
    private bool loading;
    private bool simulate;
    private bool scanning;
    private bool usbOperationStalled;
    private TimeSpan scanStarted;
    private TimeSpan nextUsbPoll;
    private bool exitRequested;
    private bool closing;
    private TimeSpan sensorValidAfter = TimeSpan.MinValue;
    private string[] sensorKeys = [];
    private CancellationTokenSource? capture;

    internal MainWindow(bool trayLaunch, bool demo, SettingsStore store, AppSettings settings, string? startupNotice)
    {
        settingsWriter = new(store.Save);
        this.settings = settings;
        InitializeComponent();
        AppPalette.Apply(settings.Theme);

        monitor = new(clock);
        timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Refresh();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowDashboard());
        pauseMenu = new("Pause fan control", null, (_, _) => PauseControl());
        resumeMenu = new("Resume fan control", null, (_, _) => ResumeControl());
        var modes = new Forms.ToolStripMenuItem("Cooling mode");
        foreach (var mode in Enum.GetValues<CoolingMode>())
        {
            var item = new Forms.ToolStripMenuItem(mode.ToString(), null, (_, _) => ApplyModeFromTray(mode));
            modeMenus.Add(mode, item);
            modes.DropDownItems.Add(item);
        }
        modes.DropDownOpening += (_, _) => FillModeMenu(modes);
        menu.Items.Add(modes);
        menu.Items.Add(pauseMenu);
        menu.Items.Add(resumeMenu);
        overlayMenu = new("Show desktop stats", null, (_, _) => ToggleOverlayFromTray());
        menu.Items.Add(overlayMenu);
        updateMenu = new("Update available", null, (_, _) => ShowUpdatePage()) { Visible = false };
        menu.Items.Add(updateMenu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Exit());
        tray = new()
        {
            Text = "Llano Ultra Control",
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ??
                (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone(),
            ContextMenuStrip = menu,
            Visible = true
        };
        Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle,
            Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        SourceInitialized += (_, _) =>
        {
            var area = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            MinWidth = Math.Min(MinWidth, area.Width / dpi.DpiScaleX);
            MinHeight = Math.Min(MinHeight, area.Height / dpi.DpiScaleY);
            Width = Math.Min(Width, area.Width / dpi.DpiScaleX);
            Height = Math.Min(Height, area.Height / dpi.DpiScaleY);
        };
        SizeChanged += (_, e) =>
        {
            Arrange(SpeedCard, TemperatureCard, 840);
            Arrange(LightingEditor, LightingPreviewCard, 960);
            Arrange(CurveEditorCard, ProfileSettingsCard, 960);

            void Arrange(FrameworkElement first, FrameworkElement second, double compactWidth)
            {
                bool compact = e.NewSize.Width < compactWidth;
                if (e.PreviousSize.Width == 0 || (e.PreviousSize.Width < compactWidth) != compact) ArrangeCards(first, second, compact);
            }
        };
        tray.DoubleClick += (_, _) => ShowDashboard();
        tray.BalloonTipClicked += (_, _) => (notificationAction ?? ShowDashboard)();
        IsVisibleChanged += (_, _) => UpdateVisiblePage();
        StateChanged += (_, _) =>
        {
            if (initialized) UpdateVisiblePage();
        };
        Closing += WindowClosing;
        Application.Current.Exit += ApplicationExiting;
        Application.Current.SessionEnding += WindowsSessionEnding;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        initialized = true;
        LoadHistory();
        telemetry = new(clock);
        InitializePreferences();
        ComponentFilter.SelectedIndex = 0;
        ReloadProfiles();
        LoadCoolingChoice();
        InitializeLighting();
        if (demo) DemoToggle.IsChecked = true;
        else ChangeSimulation(this, null!);
        message = startupNotice;
        // Saving would replace settings that couldn't be read, so wait for the user to change something.
        if (startupNotice is not null) nextUpdateCheck = TimeSpan.MaxValue;
        _ = InitializeStartupOptionsAsync(trayLaunch);
        PowerOffAtShutdown.IsChecked = settings.PowerOffAtShutdown;
        if (trayLaunch && settings.PowerOffAtShutdown && !simulate)
            signInPower = new(clock.Elapsed);
        ChangeFanMode(this, null!);
        if (trayLaunch && settings.ResumeAtSignIn && !simulate)
        {
            var saved = settings.GetSignInProfile();
            if (saved.Validate(CoolerLimits, requireSensors: true) is { } validation) message ??= validation;
            else
            {
                driveHardware = true;
                runningProfile = saved;
                activeCoolingMode = settings.LastCoolingMode;
                controller.Start(saved, waitForStableTemperatures: true);
            }
        }
        monitorWorker = Task.Run(() => monitor.RunAsync(lifetime.Token));
        timer.Start();
        Refresh();
    }

    private void Refresh()
    {
        if (closing) return;
        // Modern Standby can suspend the app without a power event. Old samples then look like a lost sensor.
        if (clock.Elapsed - readingTime > SuspendGap && readingTime > TimeSpan.Zero) ResetAfterSuspend();
        UpdateSensorDemand();
        var live = monitor.Snapshot;
        TimeSpan now = clock.Elapsed;
        readingTime = now;
        if (simulate)
        {
            readings = [
                new(DemoCpuId, Component.Cpu, "Simulated CPU", "Package", "°C",
                    DemoSensorLoss.IsChecked == true ? null : DemoCpu.Value, now),
                new(DemoGpuId, Component.Gpu, "Simulated GPU", "Temperature", "°C",
                    DemoGpuLoss.IsChecked == true ? null : DemoGpu.Value, now)
            ];
            temperatureSensors = readings;
        }
        else
        {
            readings = live.Readings;
            temperatureSensors = live.TemperatureSensors;
        }
        bool usingHelperReadings = UpdateTelemetry(live, now);
        var cpu = PreferredTemperature(Component.Cpu);
        var gpu = PreferredTemperature(Component.Gpu);
        hasUsableCpuTemperature = cpu is not null; // PreferredTemperature already checks age and range.
        var page = DashboardVisible ? Navigation.SelectedItem : null;
        if (page == OverviewPage)
        {
            if (simulate)
            {
                DemoCpuLabel.Text = $"Simulated CPU temperature  ·  {DemoCpu.Value:0}°C";
                DemoGpuLabel.Text = $"Simulated GPU temperature  ·  {DemoGpu.Value:0}°C";
            }
            CpuTile.Text = cpu?.Display ?? "Unavailable";
            GpuTile.Text = gpu?.Display ?? "Unavailable";
            CpuLevel.Value = cpu?.Value ?? 0;
            GpuLevel.Value = gpu?.Value ?? 0;
            CpuSource.Text = cpu?.Name ?? "";
            GpuSource.Text = gpu?.Hardware ?? "";
            CpuTile.ToolTip = cpu?.Caption;
            GpuTile.ToolTip = gpu?.Caption;
        }
        else if (page == SensorsPage)
        {
            UpdateSensorSummaries(cpu, gpu, live != SensorSnapshot.Empty);
            UpdateReadingsGrid();
        }
        else if (page == FanPage) UpdateSensorSelectors();
        else if (page == SettingsPage)
        {
            SensorSource.Text = simulate ? "Simulated CPU and GPU inputs" :
                usingHelperReadings ? "CPU readings available through the telemetry helper." : live.Status;
        }

        if (scanning && !usbOperationStalled && now - scanStarted >= TimeSpan.FromSeconds(5))
        {
            usbOperationStalled = true;
            Interlocked.Increment(ref controlGeneration);
            coolerStatus = null;
            usbReadFailure = "Windows is still completing a USB operation. Reconnect the cooler if it does not recover.";
            HidDetails.Text = $"{hidSummary}\n{usbReadFailure}";
        }

        UpdateAutomation(now);
        var decision = controller.Update(now, CurrentTemperatures(cpu, gpu),
            connected: !driveHardware || coolerStatus is { Powered: true },
            currentRpm: simulate ? lastDecision.TargetRpm :
                driveHardware && coolerStatus is { Powered: true } status ? status.SettingRpm : null);
        decision = UpdateCoolingTest(decision, now, cpu?.Value, gpu?.Value);
        decision = noiseLimiter.Apply(decision, settings.NoiseLimit, DateTime.Now.Hour, now, cpu?.Value, gpu?.Value);
        lastDecision = decision;
        UpdateTemperatureFeatures(now, cpu?.Value, gpu?.Value);
        CheckForUpdatesWhenDue(now);
        int? observedRpm = simulate ? decision.TargetRpm : coolerStatus is { } current
            ? current.Powered ? current.SettingRpm : 0 : null;
        RecordHistory(observedRpm, cpu, gpu);
        UpdateStatsOverlay(observedRpm, cpu, gpu);
        if (DashboardVisible) UpdateFanDashboard(decision);
        pauseMenu.Enabled = controller.Enabled;
        resumeMenu.Enabled = !controller.Enabled && runningProfile is not null;
        foreach (var (mode, item) in modeMenus) item.Checked = controller.Enabled && activeCoolingMode == mode;
        string trayText = decision.State == FanState.SensorFallback ? "Llano Ultra Control · Sensor unavailable" :
            controller.Enabled && decision.TargetRpm is int target ? $"Llano Ultra Control · {target:N0} RPM" : "Llano Ultra Control";
        if (tray.Text != trayText) tray.Text = trayText;
        TryPowerOnAtSignIn(now);
        bool fastUsb = DashboardVisible || driveHardware && controller.Enabled || pendingLighting is not null || signInPower is not null ||
            settings.StatsOverlay is { Enabled: true } overlay && overlay.Metrics.HasFlag(StatsMetrics.CoolerRpm);
        if (!scanning && !powerChanging && !closing && (fastUsb || now >= nextUsbPoll))
        {
            nextUsbPoll = now + TimeSpan.FromSeconds(4);
            _ = ScanCoolerAsync(driveHardware ? decision.TargetRpm : null);
        }
    }

    private bool DashboardVisible => IsVisible && WindowState != WindowState.Minimized;

    private static void ArrangeCards(FrameworkElement first, FrameworkElement second, bool stacked)
    {
        // Reflow the same controls at the breakpoint so drafts, selection and keyboard focus survive resizing.
        Grid.SetColumnSpan(first, stacked ? 3 : 1);
        Grid.SetColumn(second, stacked ? 0 : 2);
        Grid.SetColumnSpan(second, stacked ? 3 : 1);
        Grid.SetRow(second, Grid.GetRow(first) + (stacked ? 1 : 0));
        second.Margin = stacked ? new Thickness(0, 16, 0, 0) : default;
    }

    private void UpdateSensorDemand()
    {
        bool detailed = DashboardVisible && (Navigation.SelectedItem == SensorsPage || Navigation.SelectedItem == FanPage) ||
            controller.Enabled && runningProfile is { Mode: FanMode.SharedCurve } profile &&
            profile.ActiveSensors.Any(id => !SensorSelection.IsHardwareCpuSensor(id) &&
                !id.StartsWith("lhm:/gpu", StringComparison.Ordinal) &&
                !id.StartsWith("hwinfo:", StringComparison.Ordinal) && id is not (DemoCpuId or DemoGpuId));
        var overlay = settings.StatsOverlay;
        monitor.SetDemand(detailed, DashboardVisible && Navigation.SelectedItem == SensorsPage,
            overlay.Enabled ? overlay.Metrics : StatsMetrics.None, enabled: !simulate,
            idle: !DashboardVisible && !controller.Enabled && !overlay.Enabled);
    }

    private void UpdateFanDashboard(FanDecision decision)
    {
        if (Navigation.SelectedItem == OverviewPage) UpdateCoolingDashboard(decision);
        bool automatic = runningProfile?.Mode == FanMode.Automatic;
        string rpm = decision.TargetRpm is { } target ? $"{target:N0} RPM" : "—";
        string action = driveHardware ? "" : " preview";
        FanStatus.Text = decision.State switch
        {
            FanState.WaitingForCooler => coolerStatus is { Powered: false } ? "Cooler is off. Turn it on in Settings." :
                cooler is null ? "Cooler USB connection lost. Check the data cable." : "Waiting for the cooler to respond over USB.",
            FanState.WaitingForSensors => automatic ? "Waiting for a CPU temperature." : "Waiting for all selected temperatures.",
            FanState.StabilizingSensors => "Letting temperature readings settle before resuming cooling.",
            FanState.SensorFallback => automatic ? $"CPU temperature lost. Using the preset maximum of {rpm}." :
                $"A selected sensor is unavailable. Profile maximum {rpm}.",
            FanState.Fixed => $"{runningProfile?.Name}  ·  Fixed speed{action}  ·  {rpm}",
            FanState.Smart => $"{runningProfile?.Name}  ·  {(automatic ? "Automatic" : "Custom")}{action}  ·  {rpm}",
            FanState.DialOverride => "The physical dial is in control. Apply a cooling mode to resume.",
            _ => "Cooling paused"
        };
        FanStatus.Foreground = (Brush)FindResource(decision.State == FanState.SensorFallback ? "Warning" : "Muted");
        UpdateControlAvailability();
        if (Footer.Text != (message ?? "")) Footer.Text = message ?? "";
    }

    private void UpdateControlAvailability()
    {
        bool available = coolerStatus is { Powered: true };
        ConnectionMode.Text = simulate ? "Simulation" : available ? "Connected · On" :
            coolerStatus is { Powered: false } ? "Connected · Off" : cooler is { Identity.Verified: false }
                ? "Control unavailable" : cooler is not null ? "USB response pending" : "USB disconnected";
        ConnectionDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, simulate ? "Accent" : available ? "RpmSeries" : "Muted");
        PauseButton.Visibility = VisibilityFor(controller.Enabled);
        // Tab changes call Refresh immediately. Only the header and footer are shared by every tab.
        var page = Navigation.SelectedItem;
        if (page == OverviewPage || page == FanPage) UpdateCoolingActions();
        if (page == OverviewPage) UpdateCoolingTestControls();
        if (page == OverviewPage || page == SettingsPage) UpdateRecoveryHelp();
        if (page == SettingsPage)
        {
            CaptureButton.IsEnabled = capture is not null || cooler?.Identity.Verified == true;
            UpdatePowerControls();
        }
        if (page != LightingPage) return;
        UpdateLightingActions();
        LightingDeviceStatus.Text = simulate ? "Simulation is active." : coolerStatus switch
        {
            { Powered: true, LightingEnabled: true } status => $"Cooler brightness {status.BrightnessPercent:N0}%",
            { Powered: true } => "Cooler lighting off",
            { Powered: false } => "Cooler powered off",
            _ => "Waiting for cooler status…"
        };
    }

    private void ResumeControl()
    {
        if (runningProfile is null) return;
        Interlocked.Increment(ref controlGeneration);
        controlledDevice = null;
        fanWrites.Reset();
        controller.Start(runningProfile);
        message = null;
        Refresh();
    }

    private void PauseFan(object sender, RoutedEventArgs e) => PauseControl();

    private void PauseControl(bool refresh = true)
    {
        Interlocked.Increment(ref controlGeneration);
        controlledDevice = null;
        pendingLighting = null;
        pendingHeat = null;
        controller.Pause();
        if (refresh) Refresh();
    }

    private void ChangePage(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, Navigation)) UpdateVisiblePage();
    }

    private void UpdateVisiblePage()
    {
        if (!initialized || closing) return;
        if (DashboardVisible && Navigation.SelectedItem == OverviewPage) ShowHistory(DateTimeOffset.UtcNow);
        ShowAutomationSettings();
        Refresh();
        UpdateLighting();
    }

    private void ChangeSimulation(object sender, RoutedEventArgs e)
    {
        if (!initialized) return;
        bool wasSimulating = simulate;
        simulate = DemoToggle.IsChecked == true;
        if (simulate) signInPower = null;
        ForgetAutomation();
        runningProfile = null;
        activeCoolingMode = null;
        if (wasSimulating != simulate)
        {
            if (!simulate) sensorValidAfter = clock.Elapsed;
            demoHistory = new();
            ShowHistory(DateTimeOffset.UtcNow);
        }
        driveHardware = false;
        PauseControl(refresh: false);
        message = null;
        SimulationCard.Visibility = VisibilityFor(simulate);
        if (wasSimulating && !simulate && ProfilesList.SelectedItem is string name)
        {
            SharedSensors.UnselectAll();
            CpuSensor.SelectedIndex = GpuSensor.SelectedIndex = -1;
            Refresh();
            var saved = settings.Profiles.First(p => p.Name == name);
            UpdateSensorSelectors(saved.SharedSensors, saved.CpuSensor, saved.GpuSensor, force: true);
        }
        else Refresh();
    }

    private async Task InitializeStartupOptionsAsync(bool trayLaunch)
    {
        ResumeAtSignIn.IsChecked = settings.ResumeAtSignIn;
        UpdateSignInLabel();
        SetSchedulerBusy(true);
        if (!StartupRegistration.IsInstalled)
        {
            StartupStatus.Text = "Needs the installed (MSI) version of the app.";
            SetSchedulerBusy(false);
            return;
        }

        StartupStatus.Text = "Checking Windows startup…";
        try
        {
            // Scheduler RPC can stall. Migration must finish before either task is queried.
            bool enabled = await Task.Run(() =>
            {
                if (trayLaunch && runningAsAdministrator) StartupRegistration.TryMigrateElevatedStartup();
                return StartupRegistration.TelemetryEnabled();
            });
            if (!closing) helperEnabled = enabled;
        }
        catch (Exception error) { Debug.WriteLine(error); }
        if (closing) return;
        try { await ReadStartupStateAsync(); }
        finally { if (!closing) SetSchedulerBusy(false); }
    }

    private async Task ReadStartupStateAsync()
    {
        try
        {
            var startup = await Task.Run(StartupRegistration.GetStartup);
            if (closing) return;
            StartAtSignIn.IsChecked = startup.Enabled;
            StartupStatus.Text = startup.Elevated ? "This still uses an older setup with administrator rights. It updates at your next sign-in, or when you enable sensor and FPS access." : "";
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            if (closing) return;
            StartAtSignIn.IsChecked = false;
            StartupStatus.Text = "Couldn’t read this setting from Windows Task Scheduler, so it may be out of date.";
        }
    }

    private void UpdateSignInLabel()
    {
        var profile = settings.GetSignInProfile();
        string choice = profile.Mode == FanMode.Fixed
            ? $"{profile.Name} ({CoolerLimits.Quantize(profile.FixedRpm, profile.MinimumRpm, profile.MaximumRpm):N0} RPM)"
            : profile.Name;
        ResumeAtSignIn.Tag = $"Starts with the last cooling mode you applied: {choice}.";
    }

    private void SaveStartup(object sender, RoutedEventArgs e)
    {
        if (schedulerBusy) return;
        startupSave = SaveStartupAsync(StartAtSignIn.IsChecked == true);
    }

    private void SaveResume(object sender, RoutedEventArgs e) =>
        Persist(settings with { ResumeAtSignIn = ResumeAtSignIn.IsChecked == true });

    private async Task SaveStartupAsync(bool enabled)
    {
        bool focused = StartAtSignIn.IsKeyboardFocused;
        SetSchedulerBusy(true);
        try
        {
            await Task.Run(() => StartupRegistration.SetAtSignIn(enabled));
            if (Dispatcher.HasShutdownStarted) return;
            StartupStatus.Text = "";
        }
        catch (Exception error)
        {
            if (closing) return;
            StartAtSignIn.IsChecked = !enabled;
            StartupStatus.Text = "Couldn’t change this setting. " + error.Message;
        }
        finally
        {
            if (!closing)
            {
                SetSchedulerBusy(false);
                // Disabling the switch while it saved dropped keyboard focus.
                if (focused && IsActive && StartAtSignIn.IsVisible) StartAtSignIn.Focus();
            }
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (closing) return;
            ResetAfterSuspend();
            Refresh();
        });
    }

    private void ResetAfterSuspend()
    {
        Interlocked.Increment(ref controlGeneration);
        controlledDevice = null;
        readingTime = sensorValidAfter = clock.Elapsed;
        controller.InvalidateConnection();
        if (coolingTest is not null) EndCoolingTest(new(null, "The test stopped because the laptop went to sleep.", []));
        noiseLimiter.Reset();
        temperatureAlert.Reset();
        temperatureLighting.Reset();
        _ = windowsCpuClock.StopAsync();
    }

    private void NotifyWhenHidden(string text)
    {
        if (!DashboardVisible) Notify(text);
    }

    private void Notify(string text, Forms.ToolTipIcon icon = Forms.ToolTipIcon.Warning, Action? clicked = null)
    {
        if (closing) return;
        notificationAction = clicked;
        tray.ShowBalloonTip(10000, "Llano Ultra Control", text, icon);
    }

    private void ShowMessage(string text) => Footer.Text = message = text;
    internal void ShowDashboard()
    {
        if (closing) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (closing) return;
        e.Cancel = true;
        if (exitRequested) return;
        if (settings.CloseToTray) Hide();
        else _ = Dispatcher.BeginInvoke(Exit);
    }

    private void ExitClick(object sender, RoutedEventArgs e) => Exit();
    private async void Exit()
    {
        if (closing || exitRequested) return;
        exitRequested = true;
        // Keep cooling active while the user can still return to the dashboard and retry.
        IsEnabled = false;
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            // Applying a Windows startup change can enqueue one more settings snapshot.
            await startupSave.WaitAsync(budget.Token);
            Task<Exception?> save;
            Exception? failure;
            do
            {
                save = pendingSettingsSave;
                failure = await save.WaitAsync(budget.Token);
            } while (save != pendingSettingsSave);
            if (failure is not null && !ConfirmDiscardSettings("The latest settings couldn’t be saved.")) return;
        }
        catch (OperationCanceledException)
        {
            if (!ConfirmDiscardSettings("Settings are still being saved.")) return;
        }
        if (closing) return;
        var workers = Task.WhenAll(BeginShutdown(), ApplyExitChoiceAsync());
        Hide();
        statsOverlay?.Hide();
        try { await workers.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) { Debug.WriteLine($"Shutdown cleanup: {error.Message}"); }
        finally { Application.Current.Shutdown(); }
    }

    private bool ConfirmDiscardSettings(string reason)
    {
        if (MessageBox.Show(reason + "\n\nExit anyway? Recent changes may be lost.", "Llano Ultra Control",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes) return true;
        exitRequested = false;
        IsEnabled = true;
        ShowDashboard();
        return false;
    }

    private void ApplicationExiting(object sender, ExitEventArgs e)
    {
        Application.Current.Exit -= ApplicationExiting;
        // Windows can end the session directly. Only that synchronous callback needs a bounded wait.
        if (shutdownWorkers is not null) return;
        // Only join work that can complete without another dispatcher callback.
        try { Task.WhenAll(BeginShutdown(), pendingSettingsSave).Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException error) { Debug.WriteLine(error); }
    }

    private Task BeginShutdown()
    {
        closing = true;
        Interlocked.Increment(ref controlGeneration);
        timer.Stop();
        StopLightingPreview();
        lifetime.Cancel();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        Application.Current.SessionEnding -= WindowsSessionEnding;
        shortcuts.Dispose();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Icon?.Dispose();
        tray.Dispose();
        telemetry.Request(TelemetryRequest.None);
        // SensorMonitor closes driver handles in its finally block. Let the independent cleanups run together.
        return shutdownWorkers = Task.WhenAll(monitorWorker, windowsCpuClock.StopAsync(),
            fpsCapture.StopAsync(), SaveHistoryOnExitAsync());
    }
}
