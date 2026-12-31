# Architecture

A map for changing the code. See the [USB protocol](usb-protocol.md) for the cooler's reports and [Build from source](build.md) for commands.

## Projects

| Path | Role |
| --- | --- |
| `src/Llano.Core` | Decisions and data: fan control, automation, noise limit, settings, history and the USB report format. No Windows calls, no clock and no threads. Time is always passed in. |
| `src/Llano.App` | The WPF app: USB transfers, sensors, the telemetry helper, Task Scheduler and the interface. |
| `installer` | The MSI, the native launcher and the uninstall cleanup. |
| `tests/Llano.Checks` | Checks that run on any system. It links the app files that don't need WPF. |
| `tests/Installer`, `tests/Launcher` | Checks that run on the Windows CI machine and during the installer build. |

## One refresh

`MainWindow.Refresh` runs every second on the interface thread and never waits for hardware.

1. Take the latest snapshot from `SensorMonitor` and, when it is needed, the telemetry helper.
2. `SensorSelection` picks the CPU and GPU temperature.
3. `CoolingAutomation` picks the profile, `FanController` picks a speed, and `NoiseLimiter` may cap it.
4. `ScanCoolerAsync` reads the cooler on a worker thread and writes only if its speed differs.

`MainWindow` is one class split by topic into `MainWindow.*.cs`. Put new decisions in `Llano.Core`, or in a file without WPF that the checks can link, and keep the window to wiring.

## Processes

- **App.** Standard permissions. It owns the settings and the cooler.
- **Telemetry helper.** The same executable, started with administrator rights by a scheduled task when the app needs it. It returns CPU readings and FPS over a named pipe and exits when the app disconnects. It never opens the cooler and never writes to a folder that the user controls.
- **Launcher.** Clears the environment before any elevated start, so a user's variables can't load code into the helper.

## Rules to keep

- **Losing a temperature means more cooling, never less.** A reading that is old, impossible or missing must not count as cool. `SensorFreshness` and `SensorSelection.IsBelievable` decide this for every feature.
- **Write only to a verified cooler.** `HidIdentity.Verified` checks the USB ID, revision, usage and report sizes.
- **The dial wins.** Taking control back needs an action from the user.
- **Every USB write checks `controlGeneration`.** Pausing, sleep or a power change raises it, so a late worker can't act on an old decision.
- **Use `RestartableWorker`** for background work that stops and starts. An unexpected error must not prevent the next start.
- **Treat other programs' data as hostile.** HWiNFO memory, pipe replies, PresentMon output, imported files and settings are all checked before use.
