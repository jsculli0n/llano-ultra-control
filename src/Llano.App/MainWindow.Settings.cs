using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Llano.Core;

namespace Llano.App;

public partial class MainWindow
{
    internal static string ReleaseVersion => typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
    private Version? availableUpdate;

    private void InitializePreferences()
    {
        ThemePicker.SelectedIndex = (int)settings.Theme;
        CloseToTray.IsChecked = settings.CloseToTray;
        InitializeOverlayPreferences();
        InitializeAutomationPreferences();
        AboutVersion.Text = $"Version {ReleaseVersion}  ·  {(StartupRegistration.IsInstalled ? "Installed" : "Portable")}";
        foreach (var button in new[] { OpenGuide, OpenLicence, OpenNotices })
            button.IsEnabled = File.Exists(Path.Combine(AppContext.BaseDirectory, (string)button.Tag));
    }

    private void Persist(AppSettings next)
    {
        // Build subsequent edits from this snapshot immediately. Editors replace arrays on change.
        var previous = settings;
        settings = next;
        if (previous.SelectedProfile != next.SelectedProfile || previous.Profiles != next.Profiles ||
            previous.LastCoolingMode != next.LastCoolingMode || previous.ManualRpm != next.ManualRpm ||
            previous.LastCustomProfile != next.LastCustomProfile)
            UpdateSignInLabel();
        QueueSettingsSave();
    }

    private void RetrySave(object sender, RoutedEventArgs e) => QueueSettingsSave();

    private void QueueSettingsSave()
    {
        var batch = settingsWriter.Enqueue(settings);
        if (batch == pendingSettingsSave) return;
        pendingSettingsSave = batch;
        RetrySettings.IsEnabled = false;
        _ = ShowSaveResultAsync(batch);
    }

    private async Task ShowSaveResultAsync(Task<Exception?> batch)
    {
        var error = await batch;
        // A newer batch can start before this continuation reaches the dispatcher.
        if (closing || batch != pendingSettingsSave) return;
        SettingsWarning.Visibility = VisibilityFor(error is not null);
        RetrySettings.IsEnabled = error is not null;
        SettingsWarningText.Text = error is null ? "" :
            "Couldn’t save settings. Changes apply to this session only.";
        SettingsWarning.ToolTip = error?.Message;
    }

    private void ChangeTheme(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || ThemePicker.SelectedIndex < 0) return;
        var selected = (AppTheme)ThemePicker.SelectedIndex;
        if (selected == settings.Theme) return;
        Persist(settings with { Theme = selected });
        AppPalette.Apply(selected);
        SpeedGauge.InvalidateVisual();
        SpeedHistory.InvalidateVisual();
        CurvePlot.InvalidateVisual();
        UpdateLighting();
        FanStatus.Foreground = (System.Windows.Media.Brush)FindResource(
            lastDecision.State == FanState.SensorFallback ? "Warning" : "Muted");
    }

    private void ChangeSettingsSection(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || !ReferenceEquals(e.Source, SettingsSections)) return;
        object section = SettingsSections.SelectedItem;
        GeneralSettings.Visibility = VisibilityFor(section == GeneralSection);
        UsbSettings.Visibility = VisibilityFor(section == UsbSection);
        OverlaySettings.Visibility = VisibilityFor(section == OverlaySection);
        DiagnosticSettings.Visibility = VisibilityFor(section == DiagnosticSection);
        AboutSettings.Visibility = VisibilityFor(section == AboutSection);
        AutomationSettings.Visibility = VisibilityFor(section == AutomationSection);
        ShortcutSettings.Visibility = VisibilityFor(section == ShortcutSection);
        ShowAutomationSettings();
        SettingsScroll.ScrollToTop();
    }

    private void SaveTrayPreference(object sender, RoutedEventArgs e) =>
        Persist(settings with { CloseToTray = CloseToTray.IsChecked == true });

    private void OpenReleaseDocument(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string file }) return;
        string path = Path.Combine(AppContext.BaseDirectory, file);
        if (!File.Exists(path))
        {
            AboutStatus.Text = $"The file {file} is missing from the app folder.";
            return;
        }
        try
        {
            string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            using var editor = Process.Start(new ProcessStartInfo(notepad) { ArgumentList = { path } });
            AboutStatus.Text = "";
        }
        catch (Win32Exception error) { AboutStatus.Text = "Couldn’t open the document. " + error.Message; }
    }

    private async void CheckForUpdates(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        OpenUpdateButton.Visibility = Visibility.Collapsed;
        availableUpdate = null;
        UpdateStatus.Text = "Checking GitHub…";
        try
        {
            Version latest = await ReleaseUpdates.LatestAsync(lifetime.Token);
            if (closing) return;
            int comparison = latest.CompareTo(Version.Parse(ReleaseVersion));
            UpdateStatus.Text = comparison switch
            {
                > 0 => $"Version {latest} is available.",
                0 => "You have the latest version.",
                _ => $"The latest public release is {latest}. You’re running {ReleaseVersion}."
            };
            if (comparison > 0)
            {
                availableUpdate = latest;
                OpenUpdateButton.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or JsonException or InvalidDataException)
        {
            Debug.WriteLine(error);
            if (!closing) UpdateStatus.Text = "Couldn’t check GitHub for updates. Try again later.";
        }
        finally
        {
            if (!closing) CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void OpenUpdate(object sender, RoutedEventArgs e)
    {
        if (availableUpdate is not { } version) return;
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(ReleaseUpdates.ReleasePage(version)) { UseShellExecute = true });
        }
        catch (Win32Exception error)
        {
            Debug.WriteLine(error);
            UpdateStatus.Text = "Couldn’t open the download page in your browser.";
        }
    }

    private void UpdateRecoveryHelp()
    {
        PowerRow.Tag = simulate ? "Turn off simulation mode under Diagnostics to control the cooler." :
            coolerStatus is { Powered: false } ? "Turn it on here, or hold the power button on the cooler." :
            cooler is null ? "Plug in the power adapter and connect one V12 Ultra with its USB data cable." :
            coolerStatus is null ? usbReadFailure ?? "It hasn’t responded over USB yet." : "";

        string action = simulate ? "" : coolerStatus switch
        {
            { Powered: false } => "Turn cooler on",
            null => "Check USB connection",
            _ => ""
        };
        CoolingHelp.Visibility = VisibilityFor(action.Length > 0);
        CoolingHelp.Content = action;
    }

    private void OpenCoolingHelp(object sender, RoutedEventArgs e)
    {
        Navigation.SelectedItem = SettingsPage;
        SettingsSections.SelectedItem = UsbSection;
    }
}
