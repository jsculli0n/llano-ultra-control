using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Llano.Core;

namespace Llano.App;

public partial class MainWindow
{
    private GlobalShortcuts shortcuts = null!;
    private bool loadingPreferences;
    private TimeSpan nextUpdateCheck = TimeSpan.FromMinutes(1);
    private readonly Dictionary<ShortcutAction, TextBox> shortcutBoxes = new();

    private sealed record ChoiceOption(string Name, CoolingChoice? Choice);

    private void InitializeAutomationPreferences()
    {
        shortcuts = new(RunShortcut);
        loadingPreferences = true;
        int[] speeds = Enumerable.Range(0, 26).Select(step => 300 + 100 * step).ToArray();
        NoiseMaximum.ItemsSource = speeds.Where(rpm => rpm is >= 500 and <= 2500).ToArray();
        ExitSpeed.ItemsSource = speeds;
        string[] hours = Enumerable.Range(0, 24).Select(hour => new TimeOnly(hour, 0).ToString("t", CultureInfo.CurrentCulture)).ToArray();
        NoiseFrom.ItemsSource = NoiseTo.ItemsSource = hours;
        AlertCpu.ItemsSource = new[] { 80, 85, 90, 95, 100 }.Append(settings.TemperatureAlert.CpuCelsius).Distinct().Order().ToArray();
        AlertGpu.ItemsSource = new[] { 75, 80, 85, 87, 90, 95 }.Append(settings.TemperatureAlert.GpuCelsius).Distinct().Order().ToArray();

        NoiseEnabled.IsChecked = settings.NoiseLimit.Enabled;
        NoiseMaximum.SelectedItem = settings.NoiseLimit.MaximumRpm;
        NoiseScheduled.IsChecked = settings.NoiseLimit.Scheduled;
        NoiseFrom.SelectedIndex = settings.NoiseLimit.FromHour;
        NoiseTo.SelectedIndex = settings.NoiseLimit.ToHour;
        AlertEnabled.IsChecked = settings.TemperatureAlert.Enabled;
        AlertCpu.SelectedItem = settings.TemperatureAlert.CpuCelsius;
        AlertGpu.SelectedItem = settings.TemperatureAlert.GpuCelsius;
        ExitChoice.SelectedIndex = (int)settings.OnExit.Action;
        ExitSpeed.SelectedItem = settings.OnExit.Rpm;
        UpdateChecks.IsChecked = settings.CheckForUpdates;
        loadingPreferences = false;
        ShowDependentPreferences();

        foreach (var action in Enum.GetValues<ShortcutAction>()) AddShortcutRow(action);
        RegisterShortcuts();
        if (Version.TryParse(settings.NotifiedVersion, out var known) && known > Version.Parse(ReleaseVersion)) ShowAvailableUpdate(known);
    }

    private void ShowDependentPreferences()
    {
        NoiseSpeedRow.Visibility = NoiseScheduled.Visibility = VisibilityFor(settings.NoiseLimit.Enabled);
        NoiseHoursRow.Visibility = VisibilityFor(settings.NoiseLimit is { Enabled: true, Scheduled: true });
        AlertRow.Visibility = VisibilityFor(settings.TemperatureAlert.Enabled);
        ExitSpeed.Visibility = VisibilityFor(settings.OnExit.Action == ExitAction.SetSpeed);
        ExitRow.Tag = settings.OnExit.Action switch
        {
            ExitAction.SetSpeed => "Changes the speed as the app exits, unless the cooler’s dial is in control.",
            ExitAction.TurnOff => "This can disconnect devices plugged into the cooler’s USB hub. Turn the cooler on again here or with its power button.",
            _ => "The cooler keeps running at its last speed."
        };
    }

    private void SaveAutomationPreferences(object sender, RoutedEventArgs e)
    {
        if (!initialized || loadingPreferences) return;
        var next = settings with
        {
            NoiseLimit = new()
            {
                Enabled = NoiseEnabled.IsChecked == true,
                MaximumRpm = NoiseMaximum.SelectedItem is int limit ? limit : settings.NoiseLimit.MaximumRpm,
                Scheduled = NoiseScheduled.IsChecked == true,
                FromHour = Math.Max(0, NoiseFrom.SelectedIndex), ToHour = Math.Max(0, NoiseTo.SelectedIndex)
            },
            TemperatureAlert = new()
            {
                Enabled = AlertEnabled.IsChecked == true,
                CpuCelsius = AlertCpu.SelectedItem is int cpu ? cpu : settings.TemperatureAlert.CpuCelsius,
                GpuCelsius = AlertGpu.SelectedItem is int gpu ? gpu : settings.TemperatureAlert.GpuCelsius
            },
            OnExit = new()
            {
                Action = (ExitAction)Math.Max(0, ExitChoice.SelectedIndex),
                Rpm = ExitSpeed.SelectedItem is int rpm ? rpm : settings.OnExit.Rpm
            },
            CheckForUpdates = UpdateChecks.IsChecked == true
        };
        if (next == settings) return;
        Persist(next);
        ShowDependentPreferences();
        Refresh();
    }

    // Saved profiles can change on another tab, so the lists are rebuilt when this section opens.
    private void ShowAutomationSettings()
    {
        if (!DashboardVisible || Navigation.SelectedItem != SettingsPage || SettingsSections.SelectedItem != AutomationSection) return;
        loadingPreferences = true;
        BatteryChoice.ItemsSource = ChoiceOptions("Don’t change");
        BatteryChoice.SelectedItem = Select(BatteryChoice, settings.BatteryChoice);
        AppRuleRows.Children.Clear();
        foreach (var rule in settings.AppRules)
        {
            var choice = new ComboBox
            {
                Width = 160, DisplayMemberPath = nameof(ChoiceOption.Name), ItemsSource = ChoiceOptions(null), Margin = new Thickness(0, 0, 8, 0)
            };
            choice.SelectedItem = Select(choice, rule.Choice);
            AutomationProperties.SetName(choice, $"Cooling for {rule.Program}");
            choice.SelectionChanged += (_, _) =>
            {
                if (!loadingPreferences && choice.SelectedItem is ChoiceOption { Choice: { } selected })
                    SaveRules(settings.AppRules.Select(r => r.Program == rule.Program ? r with { Choice = selected } : r).ToArray());
            };
            var remove = new Button { Content = "Remove", Margin = new Thickness(0) };
            AutomationProperties.SetName(remove, $"Remove {rule.Program}");
            remove.Click += (_, _) =>
            {
                SaveRules(settings.AppRules.Where(r => r.Program != rule.Program).ToArray());
                ShowAutomationSettings();
                AddProgram.Focus();
            };
            AppRuleRows.Children.Add(new HeaderedContentControl
            {
                Style = (Style)FindResource("SettingRow"), Header = rule.Program,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { choice, remove } }
            });
        }
        loadingPreferences = false;

        ChoiceOption[] ChoiceOptions(string? none) =>
        [
            .. none is null ? Array.Empty<ChoiceOption>() : [new(none, null)],
            .. Enum.GetValues<CoolingMode>().Select(mode => new ChoiceOption(mode.ToString(), new(mode))),
            .. settings.Profiles.Select(profile => new ChoiceOption($"Curve: {profile.Name}", new(Profile: profile.Name)))
        ];

        static ChoiceOption? Select(ComboBox list, CoolingChoice? choice) =>
            list.Items.Cast<ChoiceOption>().FirstOrDefault(option => option.Choice == choice);
    }

    private void SaveRules(AppRule[] rules)
    {
        Persist(settings with { AppRules = rules });
        automation.RulesChanged();
        Refresh();
    }

    private bool UsedByRules(string profile) =>
        settings.BatteryChoice?.Profile == profile || settings.AppRules.Any(rule => rule.Choice.Profile == profile);

    private void RenameInRules(string from, string to)
    {
        automation.RenameProfile(from, to);
        if (!UsedByRules(from)) return;
        CoolingChoice renamed = new(Profile: to);
        if (automaticChoice?.Profile == from) automaticChoice = renamed;
        Persist(settings with
        {
            BatteryChoice = settings.BatteryChoice?.Profile == from ? renamed : settings.BatteryChoice,
            AppRules = settings.AppRules.Select(rule => rule.Choice.Profile == from ? rule with { Choice = renamed } : rule).ToArray()
        });
    }

    private void SaveBatteryChoice(object sender, SelectionChangedEventArgs e)
    {
        if (!initialized || loadingPreferences || BatteryChoice.SelectedItem is not ChoiceOption option) return;
        Persist(settings with { BatteryChoice = option.Choice });
        Refresh();
    }

    private async void ChooseProgram(object sender, RoutedEventArgs e)
    {
        AddProgram.IsEnabled = false;
        string[] running;
        try { running = await Task.Run(ForegroundProgram.RunningPrograms); }
        catch (Exception error)
        {
            Debug.WriteLine(error);
            running = [];
        }
        finally { AddProgram.IsEnabled = true; }
        if (closing) return;
        var menu = new ContextMenu { PlacementTarget = AddProgram, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (string name in running)
        {
            if (settings.AppRules.Any(rule => rule.Program.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            // An underscore in a menu header marks an access key.
            var item = new MenuItem { Header = name.Replace("_", "__") };
            item.Click += (_, _) => AddRule(name);
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        var browse = new MenuItem { Header = "Browse…" };
        browse.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose a game or app", Filter = "Programs (*.exe)|*.exe" };
            if (dialog.ShowDialog(this) == true) AddRule(Path.GetFileName(dialog.FileName));
        };
        menu.Items.Add(browse);
        menu.IsOpen = true;
    }

    private void AddRule(string program)
    {
        var rule = new AppRule(program, new(CoolingMode.Boost));
        if (!rule.IsValid() || settings.AppRules.Length >= AppRule.Maximum ||
            settings.AppRules.Any(existing => existing.Program.Equals(program, StringComparison.OrdinalIgnoreCase))) return;
        SaveRules([.. settings.AppRules, rule]);
        ShowAutomationSettings();
    }

    private void AddShortcutRow(ShortcutAction action)
    {
        string label = action switch
        {
            ShortcutAction.PauseOrResume => "Pause or resume cooling",
            ShortcutAction.ToggleOverlay => "Show or hide desktop stats",
            _ => $"Switch to {action}"
        };
        var box = new TextBox { Width = 170, IsReadOnly = true, Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(box, label);
        AutomationProperties.SetHelpText(box, "Press the keys you want to use.");
        box.PreviewKeyDown += (_, e) => RecordShortcut(action, e);
        // Release the current shortcuts while recording, so pressing one records it instead of running it.
        box.GotKeyboardFocus += (_, _) => shortcuts.Clear();
        box.LostKeyboardFocus += (_, _) => RegisterShortcuts();
        var clear = new Button { Content = "Clear", Margin = new Thickness(0) };
        AutomationProperties.SetName(clear, $"Clear shortcut: {label}");
        clear.Click += (_, _) => SaveShortcuts(settings.Shortcuts.Where(s => s.Action != action).ToArray());
        shortcutBoxes.Add(action, box);
        ShortcutRows.Children.Add(new HeaderedContentControl
        {
            Style = (Style)FindResource("SettingRow"), Header = label,
            BorderThickness = new Thickness(0, ShortcutRows.Children.Count == 0 ? 0 : 1, 0, 0),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, clear } }
        });
    }

    private void RecordShortcut(ShortcutAction action, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        // Keep Tab, Esc and plain keys for moving around the window.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        var modifiers = Keyboard.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)
        {
            if (key is not (Key.Tab or Key.Escape)) ShortcutStatus.Text = "Include Ctrl or Alt in the shortcut.";
            return;
        }
        if (key is Key.Tab or Key.F4) return;
        e.Handled = true;
        var shortcut = new Shortcut(action, (int)modifiers, KeyInterop.VirtualKeyFromKey(key));
        if (!shortcut.IsValid()) return;
        SaveShortcuts([.. settings.Shortcuts.Where(s => s.Action != action && (s.Modifiers != shortcut.Modifiers || s.Key != shortcut.Key)), shortcut]);
    }

    private void SaveShortcuts(Shortcut[] next)
    {
        Persist(settings with { Shortcuts = next });
        RegisterShortcuts();
        if (shortcutBoxes.Values.Any(box => box.IsKeyboardFocused)) shortcuts.Clear();
    }

    private void RegisterShortcuts()
    {
        if (closing) return;
        var refused = shortcuts.Register(settings.Shortcuts);
        foreach (var (action, box) in shortcutBoxes)
            box.Text = settings.Shortcuts.FirstOrDefault(s => s.Action == action) is { } shortcut ? GlobalShortcuts.Describe(shortcut) : "Not set";
        ShortcutStatus.Text = refused.Length == 0 ? "" :
            $"{string.Join(", ", refused.Select(GlobalShortcuts.Describe))} won’t work because another program already uses it.";
    }

    private void ExportProfiles(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export curves and lighting", Filter = "Llano Ultra Control file (*.json)|*.json", FileName = "llano-curves-and-lighting.json"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllBytes(dialog.FileName, ProfileExchange.Write(settings));
            BackupStatus.Text = $"Exported {Count(settings.Profiles.Length, "curve")} and {Count(settings.LightingPresets.Length, "lighting preset")}.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { BackupStatus.Text = "Couldn’t save the file. " + error.Message; }
    }

    private void ImportProfiles(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Import curves and lighting", Filter = "Llano Ultra Control file (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            using var file = File.OpenRead(dialog.FileName);
            var merged = ProfileExchange.Merge(settings, file, CoolerLimits, out int curves, out int lights);
            if (curves + lights == 0)
            {
                BackupStatus.Text = "You already have everything in that file.";
                return;
            }
            Persist(merged);
            if (curves > 0) ReloadProfiles();
            if (lights > 0) ReloadLightingPresets();
            BackupStatus.Text = $"Added {Count(curves, "curve")} and {Count(lights, "lighting preset")}." +
                (curves > 0 ? " Check the temperature sensors if the curves came from another laptop." : "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            BackupStatus.Text = "Couldn’t import the file. " + error.Message;
        }
    }

    private static string Count(int number, string item) => number == 1 ? $"1 {item}" : $"{number} {item}s";

    private void CheckForUpdatesWhenDue(TimeSpan now)
    {
        if (now < nextUpdateCheck || simulate || !settings.CheckForUpdates) return;
        nextUpdateCheck = now + TimeSpan.FromHours(1);
        // A clock that moved back must not stop the checks.
        if (settings.LastUpdateCheck is { } last && DateTimeOffset.UtcNow - last is var age && age >= TimeSpan.Zero && age < TimeSpan.FromDays(1)) return;
        _ = CheckForUpdatesInBackgroundAsync();
    }

    private async Task CheckForUpdatesInBackgroundAsync()
    {
        try
        {
            Version latest = await ReleaseUpdates.LatestAsync(lifetime.Token);
            if (closing) return;
            bool newer = latest > Version.Parse(ReleaseVersion);
            bool announce = newer && settings.NotifiedVersion != latest.ToString();
            Persist(settings with { LastUpdateCheck = DateTimeOffset.UtcNow, NotifiedVersion = newer ? latest.ToString() : null });
            if (!newer) return;
            ShowAvailableUpdate(latest);
            if (announce) Notify($"Version {latest} is available.", System.Windows.Forms.ToolTipIcon.Info, ShowUpdatePage);
        }
        // The next hourly attempt tries again.
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or JsonException or InvalidDataException)
        {
            Debug.WriteLine(error);
        }
    }

    private void ShowAvailableUpdate(Version version)
    {
        availableUpdate = version;
        UpdateStatus.Text = $"Version {version} is available.";
        OpenUpdateButton.Visibility = Visibility.Visible;
        updateMenu.Text = $"Update available: {version}…";
        updateMenu.Visible = true;
    }

    private void ShowUpdatePage()
    {
        Navigation.SelectedItem = SettingsPage;
        SettingsSections.SelectedItem = AboutSection;
        ShowDashboard();
    }
}
