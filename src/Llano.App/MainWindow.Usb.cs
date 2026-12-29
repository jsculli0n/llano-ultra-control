using System.ComponentModel;
using System.Windows;
using Llano.Core;

namespace Llano.App;

public partial class MainWindow
{
    private const string RetryingWrite = "The cooler didn’t confirm the new speed. Retrying…";
    private readonly WriteRetry fanWrites = new(maximumFailures: 3);

    private async Task ScanCoolerAsync(int? rpm)
    {
        scanning = true;
        usbOperationStalled = false;
        scanStarted = clock.Elapsed;
        string? expected = cooler?.DevicePath;
        string? owned = controlledDevice;
        var lighting = pendingLighting;
        var heat = pendingHeat;
        pendingLighting = null;
        pendingHeat = null;
        lightingInFlight = lighting is not null;
        // Keep a failed lighting write from pausing an active cooling session.
        if (lightingInFlight) rpm = null;
        int generation = Volatile.Read(ref controlGeneration);
        bool IsCurrent() => generation == Volatile.Read(ref controlGeneration);
        bool attemptedWrite = false;
        try
        {
            var (devices, status, failure, overrideDetected, writeConfirmed) = await Task.Run(() =>
            {
                var (devices, observed, failure) = coolerDiscovery.Poll(clock.Elapsed);
                if (devices.Count != 1) return (devices, observed, failure, false, false);
                var found = devices[0];
                if (observed is null || found.DevicePath != expected || !IsCurrent()) return (devices, observed, failure, false, false);
                if (observed is { Powered: true, SoftwareControl: false } && found.DevicePath == owned)
                    return (devices, observed, null, true, false);
                if (!observed.Powered || (lighting is null && (rpm is null || observed.SoftwareControl && observed.SettingRpm == rpm)))
                    return (devices, observed, null, false, false);
                (devices, observed, failure) = coolerDiscovery.Poll(clock.Elapsed, force: true);
                if (devices.Count != 1 || devices[0].DevicePath != expected || observed is not { Powered: true } || !IsCurrent())
                    return (devices, observed, failure, false, false);
                found = devices[0];
                if (!observed.SoftwareControl && found.DevicePath == owned) return (devices, observed, null, true, false);
                try
                {
                    lock (usbWriteGate)
                    {
                        if (!IsCurrent()) return (devices, observed, null, false, false);
                        attemptedWrite = true;
                        var applied = found.Apply(observed, rpm, lighting, IsCurrent);
                        return (devices, applied, null, false, applied is not null);
                    }
                }
                catch (Exception error) when (error is IOException or Win32Exception)
                {
                    if (!IsCurrent()) return (devices, observed, null, false, false);
                    (devices, observed, failure) = coolerDiscovery.Poll(clock.Elapsed, force: true);
                    if (devices.Count != 1 || devices[0].DevicePath != expected || observed is not { Powered: true })
                        return (devices, observed, failure, false, false);
                    if (!observed.SoftwareControl && found.DevicePath == owned) return (devices, observed, null, true, false);
                    throw;
                }
            });
            if (closing || powerChanging || !IsCurrent()) return;
            if (driveHardware && status is { Powered: true } &&
                (coolerStatus is not { Powered: true } || cooler?.DevicePath != devices[0].DevicePath))
            {
                sensorValidAfter = clock.Elapsed;
                controller.InvalidateConnection();
            }
            var foundCooler = devices.Count == 1 ? devices[0] : null;
            bool controlsChanged = cooler != foundCooler || coolerStatus != status || usbReadFailure != failure || overrideDetected;
            cooler = foundCooler;
            coolerStatus = status;
            usbReadFailure = failure;
            if (status is not { Powered: true } || controlledDevice != cooler?.DevicePath) controlledDevice = null;
            if (overrideDetected && IsCurrent())
            {
                controlledDevice = null;
                controller.Update(clock.Elapsed, NoTemperatures, connected: true, physicalOverride: true);
                if (heat is null) pendingLighting ??= lighting;
            }
            else if (writeConfirmed)
            {
                if (rpm.HasValue) controlledDevice = cooler?.DevicePath;
                if (heat is { } level) temperatureLighting.Confirm(level);
                else if (lighting is not null) RememberLighting(lighting);
            }
            else if (lighting is not null && heat is null && IsCurrent()) ShowMessage("The cooler was unavailable. Apply the lighting settings again.");
            if (IsCurrent() && rpm.HasValue && status is { SoftwareControl: true } && cooler?.DevicePath == expected)
            {
                controlledDevice = cooler?.DevicePath;
                if (status.SettingRpm == rpm)
                {
                    fanWrites.Reset();
                    if (message == RetryingWrite) ShowMessage("");
                }
            }
            hidSummary = devices.Count switch
            {
                0 => "V12 Ultra USB device unavailable. Check power and the USB data cable.",
                1 => cooler!.Identity.ToString(),
                _ => $"Windows reports {devices.Count} matching HID interfaces. Connect one cooler for diagnostics."
            };
            DeviceState.Text = devices.Count != 1 ? hidSummary : cooler!.Identity.Verified
                ? "V12 Ultra detected" : "Unverified HID revision or layout";
            HidDetails.Text = status is null ? $"{hidSummary}\n{failure}".TrimEnd() :
                $"{hidSummary}\nReported setting {status.SettingRpm:N0} RPM  ·  {(status.SoftwareControl ? "Software control" : "Physical dial")}";
            // The timer updates the controls each tick. Only a changed USB result needs a second update.
            if (controlsChanged && DashboardVisible) UpdateControlAvailability();
        }
        catch (Exception error)
        {
            if (closing || powerChanging || !IsCurrent()) return;
            if (attemptedWrite)
            {
                if (error is TimeoutException)
                {
                    coolerStatus = null;
                    usbReadFailure = error.Message;
                    HidDetails.Text = $"{hidSummary}\n{usbReadFailure}";
                }
                if (rpm.HasValue)
                {
                    // The next poll compares the reported speed with the target and writes again if needed.
                    if (!fanWrites.Fail())
                    {
                        ShowMessage(RetryingWrite);
                        return;
                    }
                    PauseControl();
                    NotifyWhenHidden("Cooling is paused because the cooler stopped accepting speed changes. Open the app to resume.");
                }
                // Automatic colours try again by themselves.
                if (heat is null) ShowMessage($"Couldn’t apply the cooler settings. {error.Message}");
                return;
            }
            cooler = null;
            coolerStatus = null;
            usbReadFailure = null;
            hidSummary = $"USB detection failed. {error.Message}";
            DeviceState.Text = hidSummary;
            HidDetails.Text = hidSummary;
            if (DashboardVisible) UpdateControlAvailability();
        }
        finally
        {
            scanning = false;
            usbOperationStalled = false;
            lightingInFlight = false;
            if (!closing)
            {
                if (lighting is not null && DashboardVisible && Navigation.SelectedItem == LightingPage) UpdateLightingActions();
                if (lighting is not null && driveHardware && controller.Enabled && IsCurrent() && !powerChanging)
                    Refresh();
            }
        }
    }

    private HashSet<string>? usbBaseline;

    private async void CompareUsbConnections(object sender, RoutedEventArgs e)
    {
        CompareUsb.IsEnabled = ResetUsb.IsEnabled = false;
        CopyUsb.Visibility = UsbReport.Visibility = Visibility.Collapsed;
        UsbCheckStatus.Text = "Checking USB devices…";
        try
        {
            if (usbBaseline is not { } before)
            {
                usbBaseline = await Task.Run(HidCooler.SnapshotPaths);
                ResetUsb.Visibility = Visibility.Visible;
                CompareUsb.Content = "Check connected cooler";
                UsbCheckStatus.Text = "Now reconnect only the cooler’s USB data cable. Wait a few seconds, then select Check connected cooler.";
                return;
            }
            string result = await Task.Run(() => HidCooler.CompareConnections(before));
            UsbReport.Text = $"Llano Ultra Control {ReleaseVersion} · USB comparison\n{result}";
            CopyUsb.Visibility = UsbReport.Visibility = Visibility.Visible;
            UsbCheckStatus.Text = "Read the report before you share it. Anything else you plugged in during the check may be listed too.";
            CompareUsb.Content = "Check again";
        }
        catch (IOException error) { UsbCheckStatus.Text = error.Message; }
        finally { CompareUsb.IsEnabled = ResetUsb.IsEnabled = true; }
    }

    private void ResetUsbCheck(object sender, RoutedEventArgs e)
    {
        usbBaseline = null;
        CompareUsb.Content = "Start USB check";
        ResetUsb.Visibility = CopyUsb.Visibility = UsbReport.Visibility = Visibility.Collapsed;
        UsbReport.Clear();
        UsbCheckStatus.Text = "Unplug the cooler’s USB data cable before you start again.";
    }

    private void CopyUsbReport(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(UsbReport.Text);
            UsbCheckStatus.Text = "Report copied. When you report an issue, add the model printed on the cooler.";
        }
        catch (System.Runtime.InteropServices.ExternalException) { UsbCheckStatus.Text = "Clipboard busy. Try copying again."; }
    }

    private async void CaptureInput(object sender, RoutedEventArgs e)
    {
        if (capture is not null)
        {
            capture.Cancel();
            return;
        }
        if (cooler is not { } device) return;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        capture = source;
        CaptureButton.Content = "_Stop test";
        CaptureLog.Text = "Listening for 15 seconds. Turn the dial and press the RGB button.";
        try { CaptureLog.Text = await Task.Run(() => device.CaptureAsync(source.Token)); }
        catch (Exception error) { CaptureLog.Text = $"Couldn’t run the test. {error.Message}"; }
        finally
        {
            capture = null;
            CaptureButton.Content = "_Start test";
        }
    }

    private void CopyDiagnostics(object sender, RoutedEventArgs e)
    {
        try
        {
            string historyStatus = historySaveFailed ? "\nCooling history could not be saved. Check disk space and app data permissions." :
                historyReadFailed ? "\nCooling history could not be opened. Check app data permissions." : "";
            string crash = Path.Combine(AppDataFiles.DirectoryPath, AppDataFiles.CrashReportName);
            if (File.Exists(crash))
                historyStatus += $"\nThe app closed unexpectedly on {File.GetLastWriteTime(crash):g}. Details are in %LOCALAPPDATA%\\LlanoUltraControl\\{AppDataFiles.CrashReportName}.";
            Clipboard.SetText($"Llano Ultra Control {ReleaseVersion}\n{HidDetails.Text}\n{SensorSource.Text}{historyStatus}\n{CaptureLog.Text}".TrimEnd());
            ShowMessage("Copied USB and sensor diagnostics.");
        }
        catch (System.Runtime.InteropServices.ExternalException) { ShowMessage("Clipboard busy. Try copying again."); }
    }
}
