# 1.0 release verification

Use a clean Windows 11 x64 test machine or disposable VM. Keep a test copy of the 0.7.0 MSI and settings for the upgrade test. Allow time for the cooler to reconnect on each boot.

## Downloads and installation

- Compare the ZIP and MSI hashes against `SHA256SUMS.txt`. The ZIP and MSI are unsigned.
- When rebuilding a version from a different publish folder, extract the MSI payload and compare the hashes of `LlanoUltraControl.dll` and `Llano.Core.dll` with the current self-contained build.
- Extract the ZIP and launch it as a standard user without a separately installed .NET runtime. Check that cooling starts paused, startup is described as MSI-only, and the About documents open.
- Extract the small portable ZIP on a machine with the .NET 10 Desktop Runtime (x64) and check the same flows.
- Install the MSI. Check the Start menu shortcut, version in About, and standard startup at sign-in. Upgrade with a legacy elevated startup task and verify it switches to standard permissions when sensor and FPS access is enabled or on the next sign-in.
- Install 0.7.0, create a named profile, choose a startup preference, and upgrade. Verify that the newer version preserves the profile and startup preference. The theme should default to Ember Red.
- Uninstall and confirm the shortcuts, installed app, scheduled startup tasks, and the uninstalling account’s saved profiles and preferences are removed. Reinstall and check that it starts with the default settings.
- On a test machine, verify that rolling back an uninstall preserves existing sign-in and telemetry tasks.
- In the MSI-installed app, enable sensor and FPS access under **Settings → General** and approve the Windows prompt. Exit, reopen with standard permissions, and verify the helper connects without another prompt. Verify FPS where Windows permits capture and CPU readings on a system with a supported sensor driver. With local CPU temperature available, verify that requesting an unavailable CPU clock in the overlay also requests helper data. Disable access and verify the task is removed.
- Upgrade an MSI installation with sensor and FPS access already enabled. Verify that the existing task still starts the helper through `LlanoUltraControl.exe`, that the helper connects, and that the installed app opens with standard permissions.

## Hardware and shutdown

- On the V12 Ultra revision 1601, confirm fan speed, lighting, USB power, and manual dial override. Disconnect and reconnect the data cable while cooling is enabled, then confirm the app recovers with fresh readings.
- Check the Sensors and Custom curves pages after opening from the tray. With the FPS overlay enabled, switch between a graphics app and another window and confirm the reading follows the foreground process.
- Connect a disposable keyboard through the cooler. Leave storage disconnected for this test. Verify keyboard input before and after restarting Windows.
- With automatic cooler power disabled, shut down Windows and verify that the app sends no power command. With the setting and Windows sign-in startup enabled, test both shutdown and restart. Verify that the cooler turns off at shutdown, turns on at sign-in, and restores USB control and keyboard input. Turn the cooler off manually and verify that it stays off during the same session.
- Record the machine, cooler revision and observations. Document any interruption or failed test before publishing the release.
- On an AMD Ryzen laptop without PawnIO, check that the CPU temperature shows as unavailable, not 0°C, and that HWiNFO supplies it when shared memory is on.
- Apply a custom curve with an unsaved edit and enable resume at sign-in. Save a different profile, sign out and sign back in. Confirm that the first curve's limits and sensor selections are active. Then apply Manual and confirm that the next sign-in restores its RPM.
