# User guide

## Run the app

Get the portable ZIP or MSI from the [latest release](https://github.com/jsculli0n/llano-ultra-control/releases/latest). Extract the portable ZIP before opening `LlanoUltraControl.exe` and keep the files together. Exit an older running version from the notification area before switching builds.

The MSI adds a Start menu shortcut. In setup, select **Create a desktop shortcut** if you want one. Leave **Open Llano Ultra Control** selected on the last screen to launch the app when you select **Finish**. Windows asks for administrator approval to install the MSI. The app opens with standard permissions.

Connect the cooler’s power adapter and USB data cable. Turn the cooler on and choose a mode on **Cooling**. Select **Apply** to start software cooling. Cooling starts paused on a fresh setup.

## Cooling and lighting

- **Quiet** starts at 300 RPM at light loads. **Balanced** responds to sustained heat. **Boost** provides more airflow. These presets require a CPU temperature. They also respond to the GPU when its temperature is available. **Manual** holds the selected speed.
- **Custom curves** supports shared or separate CPU and GPU curves and fixed speeds. Use **Test a temperature** to see the speed a curve gives before you apply it. **Start from a preset** loads the Quiet, Balanced or Boost points and speed limits. Nothing changes until you save or apply.
- **History** on the Cooling tab shows cooler RPM and CPU/GPU temperature together. Select a time range from 60 seconds to 24 hours. Hover over the chart for a reading, or tab to it and use the left and right arrow keys. **Home** selects the oldest visible sample and **End** follows the latest. Longer history is stored locally while the app is running. The latest five minutes have higher detail during the current session.
- **Lighting** offers presets and a preview. Use **Load from cooler** to copy its current settings, adjust the brightness or the options under **Customise**, then select **Apply to cooler**. The firmware provides five colours and four effects.
- **Colour follows temperature** on Lighting switches the cooler between blue, amber and red, at most every 30 seconds. Warm starts at 65°C and hot at 82°C on the CPU, or 8°C lower on the GPU. Applying other lighting turns it off, and lights you switch off on the cooler stay off.
- **Find a quieter speed** on Cooling compares five speeds, from 2,400 down to 700 RPM. Apply a cooling mode, start a game or another steady load, then select **Start test** and leave the load running for about nine minutes. The test repeats the first speed at the end and gives no result if the load changed. It skips slower speeds if the laptop gets too hot. A laptop that lowers its clock speed to stay cool can look fine at a slow speed, so check performance too.
- Moving the physical dial pauses software fan control. If the CPU reading is lost during an automatic preset, or a required reading is lost during a custom curve, the controller uses the configured maximum until the readings return.

## Automation and shortcuts

These are in **Settings → Automation** and **Settings → Shortcuts**.

- **Games and apps.** Select **Add…** and pick a running program or browse for one. Cooling switches when that program comes to the front, stays while it runs, and goes back about eight seconds after it closes. Rules work only while cooling is running, so apply a mode first. If you change the mode yourself, your choice stays until the program closes.
- **On battery.** Switches cooling when the laptop is unplugged. A game or app rule comes first.
- **Limit noise.** Caps presets and custom curves. Fixed speeds are not capped. The cap lifts when the CPU stays at 92°C or the GPU at 84°C, and returns after 30 seconds below 85°C and 77°C. It also lifts if the CPU temperature is lost.
- **High temperature alert.** Needs a readable temperature. While cooling is paused, some laptops give the app no CPU temperature, so the alert may not cover it. Windows can hide notifications during games.
- **Shortcuts.** Select a box and press a combination with Ctrl or Alt. The app tells you if another program already uses it.

## Settings and troubleshooting

On **Sensors**, press **Ctrl+F** to search by component, hardware or sensor name. Press **Esc** in the search box to clear the search. Clear **Temperatures only** to see other readings.

Right-click the notification area icon and open **Cooling mode** to switch presets, use a custom curve or apply your manual speed. If the cooler or a CPU temperature is unavailable, the dashboard opens instead.

The same menu shows or hides desktop stats without opening the dashboard. This saves your choice. If no readings are selected, **Choose desktop stats…** opens the overlay settings.

- **USB disconnected.** Reconnect the USB data cable at both ends. Try another laptop port or connect directly for testing.
- **Cooler not recognised.** In **Settings → Cooler & USB**, eject any storage on the cooler’s hub and disconnect hub peripherals. Leave the power adapter connected. Unplug the cooler’s USB data cable, select **Start USB check**, then reconnect only that cable. Wait a few seconds and select **Check connected cooler**. Use **Check again** if Windows is still detecting devices. **Reset** clears the comparison.

  Review the new HID interfaces and select **Copy USB report** to include the results in a [compatibility issue](https://github.com/jsculli0n/llano-ultra-control/issues/new?template=hid-report.yml). Include the model printed on the cooler and whether the vendor app recognises it. Omit serial numbers. The report excludes device paths and serial numbers. It can include unrelated devices connected during the check. No report is uploaded automatically. A different USB ID or layout needs separate verification before control is available.
- **Cooler off.** In **Settings → Cooler & USB**, choose **Turn cooler on** or hold the cooler’s physical power button. Power changes may interrupt devices attached to the cooler’s USB hub. Eject attached storage before changing power.
- **Sensor and FPS access.** In the MSI-installed app, select **Enable** next to **Sensor and FPS access** in **Settings → General** and approve once from your Windows administrator account. The helper starts when the app requests CPU temperature, CPU clock, or FPS and exits when the app releases it. Opening the app and starting at sign-in use standard permissions. Older elevated sign-in setups switch to the helper at sign-in and retain sensor access. Use the same setting to revoke access.
- **CPU temperature unavailable.** AMD Ryzen CPUs need [PawnIO](https://pawnio.eu/) or HWiNFO for a temperature. Enable sensor and FPS access, then check **Settings → Diagnostics** for the sensor source. Some other laptops need PawnIO too, or can get temperature readings from HWiNFO with **Shared Memory Support** enabled. Manual speed works when the cooler is reachable over USB.
- **Resume cooling at sign-in.** Turn this on under **Settings → General**. It needs **Start at sign-in** and shows which cooling mode will resume. Changes save as soon as you select them. Applying a custom curve to a connected cooler remembers its points, limits and sensors, including unsaved edits. You can then preview, edit or remove a saved profile and still resume the applied settings. Apply another mode to change the sign-in choice. Older installations use the previously selected profile until you apply one. Temperature-based profiles wait for five seconds of fresh readings before taking control.
- **When the app exits.** Under **Settings → General**, keep the cooler’s speed, change to a set speed or turn the cooler off. This applies when you select **Exit**, not when Windows shuts down. A set speed is skipped while the dial is in control.
- **Backup.** **Settings → General → Export…** saves your curves and lighting presets. **Import…** adds them without replacing what you have. Program rules are never included. Curves from another laptop usually need their temperature sensors chosen again.
- **Updates.** The app checks GitHub once a day and tells you when a new version is out. Turn this off under **Settings → About**, or select **Check for updates** there at any time. If a newer version is available, open the GitHub release page to download it.
- **Saved settings could not be read.** The app opens with defaults. On the next save it keeps the original in a `settings-recovery-*.json` file in `%LOCALAPPDATA%\LlanoUltraControl`.
- **Settings could not be saved.** Your changes stay active while the app is open. Point to the warning for details. Check free disk space, permissions and whether another program has `settings.json` open, then select **Retry save**. If Exit warns that changes may be lost, choose **No** to return to the dashboard and retry.
- **Desktop stats.** Go to **Settings → Stats overlay** to choose grouped readings, opacity, colours, position, layout, and text size. The click-through overlay stays visible while the app is in the notification area. **FPS** uses the bundled PresentMon console helper for the foreground app and may need administrator access. CPU clock prefers hardware readings. An **≈** before the GHz value indicates a Windows performance-counter estimate, which can track boost without administrator access.
- **Turn the cooler off at shutdown and on at sign-in.** This is off by default and also applies when restarting Windows. Keep the app running for shutdown and turn on **Start at sign-in** under **Settings → General** so the app can turn the cooler on. The app waits up to 45 seconds for the cooler to respond over USB after sign-in.
- **Themes and tray.** Switch themes or change what closing the window does under **Settings → General**. The app closes to the tray by default. Use the tray menu to reopen it or exit.
- **Simulation.** Enable it in **Settings → Diagnostics** and use **Simulation inputs** on Cooling. If a simulated CPU loss prevents a preset from starting, select **Show simulation inputs** and clear **Simulate CPU sensor loss**. The app reads USB status without writing settings while in simulation.

## Verify the download

The ZIP and MSI are unsigned. Windows may display a warning or block them under a local security policy. Download from the project’s release and compare the SHA-256 value with `SHA256SUMS.txt`. [Microsoft SmartScreen guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)

```powershell
Get-FileHash .\LlanoUltraControl-1.2.1-win-x64-portable.zip -Algorithm SHA256
```

## Uninstall

If Llano Ultra Control is running, right-click its notification area icon and select **Exit**. Open **Windows Settings → Apps → Installed apps** and uninstall **Llano Ultra Control**. Uninstall removes the app, its shortcuts, its sign-in entries, and the saved profiles and preferences for the Windows account running uninstall. Installing a newer version preserves those settings.

For the portable version, exit the app and delete its extracted files. To remove local settings and chart data, delete `settings.json`, `cooling-history.bin` and `last-crash.txt` from `%LOCALAPPDATA%\LlanoUltraControl`.

## Get support

[Open a GitHub issue](https://github.com/jsculli0n/llano-ultra-control/issues/new) with your Windows version, cooler model and revision, the app version, and steps to reproduce the issue. **Settings → Diagnostics → Copy diagnostics** copies USB and sensor information to your clipboard for you to review before sharing. If the app closed unexpectedly, `last-crash.txt` in `%LOCALAPPDATA%\LlanoUltraControl` has the error details. Review it before attaching it.
