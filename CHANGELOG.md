# Release notes

## Unreleased

- **AMD Ryzen laptops:** a CPU temperature of 0°C, which appears when the sensor driver isn’t available, is no longer trusted. It could hold the fan at its minimum speed under load and stop the high temperature alert. The app now uses HWiNFO or **Sensor and FPS access** instead, and says so when neither has a reading.
- FPS and helper readings recover from an unexpected error without restarting the app.
- Renaming a custom curve no longer undoes a cooling mode you picked while a game or battery rule was active. A rule that you remove and add again now applies.
- Cooling history is saved every ten minutes instead of every two, to write less to the disk. It is still saved when the app exits.

## 1.2.0

- **Games and apps:** switch cooling when a chosen program comes to the front, and back when it closes. Set it up in **Settings → Automation**. It works while cooling is running and never overrides Pause or the dial.
- **On battery:** choose a different cooling mode or curve for when the laptop is unplugged.
- **Noise limit:** cap the speed of presets and custom curves, all day or at certain hours. High temperatures lift the cap until the laptop has cooled down.
- **High temperature alert:** a notification when the CPU or GPU stays above a limit for 30 seconds. It is on by default at 95°C for the CPU and 87°C for the GPU.
- **Keyboard shortcuts:** change mode, pause cooling or toggle the desktop stats from any program. None are set by default.
- **Find a quieter speed:** a nine-minute test on the Cooling tab that finds the slowest speed that still cools well under your own load.
- Custom curves are in the notification area menu, under **Cooling mode**.
- Choose what the cooler does when the app exits: keep its speed, change to a set speed or turn off.
- The app checks GitHub once a day for a new version and tells you when there is one. Nothing is downloaded. Turn it off in **Settings → About**.
- Export curves and lighting presets to a file, and import them on another laptop.
- The desktop stats can show CPU power, GPU power and video memory.
- **Colour follows temperature:** the cooler’s lights change between blue, amber and red.

## 1.1.0

- Every tab has a new, consistent look. Settings and options sit in rows with the control on the right, and the tabs have icons.
- **Cooling:** the speed sits inside the gauge next to what the cooler is doing. CPU and GPU temperatures have level bars in the same colours as the history chart.
- **Lighting:** effect, colour and speed are always visible, and you pick a colour from swatches.
- **Sensors:** a clearer table, with the filters and search box above it.
- **Custom curves:** a larger chart. The speed limits and temperature sensors are no longer hidden in collapsed sections.
- **Settings:** shorter descriptions, themes shown as colour tiles, and sign-in options that save as soon as you switch them.
- A brief USB error no longer ends a cooling session. The app retries a speed change and pauses only after three failures in a row, with a notification if the window is hidden.
- After the laptop wakes from Modern Standby, automatic cooling waits for fresh readings instead of jumping to the maximum speed.
- Switch between Quiet, Balanced, Boost and Manual from the notification area icon.
- With cooling paused, the window hidden and the overlay off, sensors are read about every three seconds instead of every second.
- Long cooling history ranges draw fewer points without losing short spikes.
- Removing a custom profile asks for confirmation.
- If the app closes unexpectedly, it saves the error in `last-crash.txt` in the app data folder. **Copy diagnostics** mentions the file. Nothing is uploaded.
- The MSI and the portable ZIP no longer include unused translations, so they are smaller.

## 1.0.13

- The MSI now installs on Windows 10 version 21H2 or later (x64). Earlier versions required Windows 11.

## 1.0.12

- **Cooler not recognised?** Use **Settings → Cooler & USB → Start USB check** to compare HID interfaces before and after reconnecting the cooler. Copy the report to a GitHub compatibility issue. Unverified devices stay disabled for control.
- The tray menu can show or hide desktop stats. On Sensors, use Ctrl+F to search and Esc to clear the search box.
- History charts reuse their sample buffer. Background monitoring skips unused fields and can request temperature-only readings from the helper.
- Delayed helper replies now count towards sensor age. The app rejects duplicate settings keys and preserves the unreadable file on the next save.
- Smaller downloads keep the user guide and licences while leaving screenshots, developer documentation and debug symbols out of the packages.

- Settings save in the background. Rapid edits share a pending save, and a failed save offers **Retry save** without discarding your changes.
- Exit waits for pending preferences and asks before discarding changes if a save fails or takes too long.
- The stats overlay samples the Windows CPU clock estimate in the background and uses less memory when looking up sensor readings.
- Windows startup and telemetry setup run in the background. The dashboard stays responsive while Windows checks or updates its scheduled tasks.
- Cooling, lighting and curve panels stack in narrow windows. Sensor filters wrap, and keyboard focus has a distinct outline.
- Simulation skips live sensor polling. Background tabs do less display work, and normal exit lets FPS, sensor and history cleanup finish together.
- Sign-in can resume the exact custom curve applied to the cooler, including unsaved edits. Startup settings show the chosen profile and, for fixed speeds, its RPM.
- Cooling history supports keyboard inspection with the arrow keys, Home and End. The selected reading stays visible as new samples arrive.
- The custom curve editor rechecks whether a draft is active when the draft or active profile changes.
- Local app builds now include the same About documents as the packaged app.
- Fixed incremental MSI builds reusing an earlier app when the publish folder or its contents changed.
- Fixed automatic presets holding one speed step below their minimum after taking over from the dial.
- Fixed future samples remaining in cooling history when the clock moves back immediately after the app starts.
- The cooling dashboard shows when an active profile is waiting for the cooler or its inputs. Simulated CPU loss has a shortcut to the input controls.
- The desktop overlay skips sensor lookups for hidden CPU usage, memory and GPU metrics.
- Direct self-contained portable and installer builds now include the same runtime notices as the release packages.

## 1.0.11

- USB diagnostics now distinguish an unverified HID layout, Windows errors, timeouts, and unexpected replies. The app requests cancellation when a feature transfer stalls.
- The app skips hidden dashboard updates, checks USB less often while idle, and polls detailed sensors as needed. The FPS overlay limits capture to the foreground process.
- The MSI cleans up scheduled tasks at uninstall commit when rollback is enabled.
- Added a smaller portable ZIP for systems with the .NET 10 Desktop Runtime (x64) already installed.

## 1.0.10

- Fixed the desktop stats overlay appearing too far from the selected edge after Windows sign-in. It now uses the primary display’s current work area and repositions when its size or display scaling changes.

## 1.0.9

- The MSI starts the telemetry helper and other elevated app operations through a native launcher that replaces the inherited environment before .NET loads. Existing Windows startup tasks and sensor-access approvals keep working with the same executable path.

## 1.0.8

- Fixed the desktop overlay’s CPU clock staying at the Windows-reported base frequency on some laptops. When hardware clock readings are unavailable, the overlay uses a Windows performance-counter estimate that follows boost and marks it with **≈**. The estimate works with standard permissions.

## 1.0.7

- Replaced the administrator launch options with one **Enable sensor and FPS access** setting in the MSI-installed app. Existing helper approvals carry over, and older elevated sign-in tasks migrate to standard startup with on-demand access.
- The desktop overlay now requests hardware CPU clock readings when needed, even if a CPU temperature is already available. The Windows frequency remains available as a fallback.

## 1.0.6

- Added an optional MSI-only telemetry helper. Approve it once to let the standard-permission app request supported CPU readings and FPS on demand.
- Added 24-hour local cooling history with selectable time ranges and CPU/GPU temperatures alongside cooler RPM.
- Added a configurable, click-through overlay with grouped CPU, GPU and memory readings, cooler RPM, and optional foreground-app FPS via PresentMon.
- Added background opacity, outline, and app-theme colours for the overlay. CPU clock uses Windows frequency when a hardware clock reading is unavailable.

## 1.0.5

- The shutdown power option now turns the cooler back on when the app starts at Windows sign-in. It waits for USB to respond and leaves the cooler alone after the sign-in attempt finishes.

## 1.0.4

- Sign-in cooling waits for five seconds of fresh temperature samples. Automatic presets confirm critical heat during startup before using the maximum RPM.
- Added a manual update check under **Settings → About**. New versions open on GitHub for download.

## 1.0.3

- Added an optional administrator request on launch. The app opens with standard permissions if you cancel the Windows prompt.
- Put the app icon in the window header and redesigned the lighting preview with distinct breathing, gradient, and chase animations.
- Quiet, Balanced, and Boost require a fresh CPU temperature before starting. If the CPU reading is lost while a preset is active, the preset uses its maximum speed until readings return.
- Fixed the installer flow that opens the app after setup.
- Added uninstall confirmation and completion screens. Uninstall removes the app, its shortcuts, its sign-in entries, and the uninstalling Windows account’s saved profiles and preferences. Upgrades preserve saved settings.
- Fixed Windows startup settings showing a missing-file error when a sign-in task had never been created. Settings now displays the app's permission level separately, and Sensors shows whether LibreHardwareMonitor detected a standalone PawnIO installation.

## 1.0.2

- Added a setup screen with an optional desktop shortcut and an option to open the app when setup finishes.
- Added the app icon to the Start menu shortcut and Windows Installed Apps.
- Added a restart-as-administrator action to Sensors when CPU temperature is unavailable.

## 1.0.1

- Fixed the MSI rejecting compatible Windows 11 x64 systems by reading the build number from the 64-bit Windows registry.

## 1.0.0

- First public release with automatic cooling presets, manual RPM, custom fan curves, sensor readings, and USB lighting and power control.
- Added Ember Red, Violet, Ice Blue, and Graphite themes with immediate switching and saved preferences.
- Reorganised Settings into General, Cooler & USB, Diagnostics, and About. Added a preference for closing to the tray.
- Added recovery links for an unresponsive, disconnected, or powered-off cooler and for unavailable temperature readings.
- Reopening the app brings its existing 1.0 window forward.
- Included separate self-contained Windows x64 portable ZIP and MSI downloads with SHA-256 hashes.

### Compatibility

Windows 11 x64. USB fan, lighting, and power control verified on the Llano V12 Ultra revision `1601` with USB ID `374A:B101`. Laptop sensors vary by model and driver. The cooler’s power command was tested directly. Clean-machine installation and end-to-end Windows shutdown tests were not performed for this release. Power changes may interrupt the cooler’s USB hub.

The release files are unsigned. Windows may display a download warning or block execution under its security policy. See the README for verification and installation steps.
