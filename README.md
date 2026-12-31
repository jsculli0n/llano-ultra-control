# Llano Ultra Control

An open-source, lightweight alternative to Myth.cool for the Llano V12 Ultra cooling pad. Control the external fan and RGB lighting over USB, see how cooling responds to CPU and GPU temperatures, and keep an eye on performance with a compact desktop overlay.

**[Download the Windows MSI](https://github.com/jsculli0n/llano-ultra-control/releases/download/v1.2.0/LlanoUltraControl-1.2.0-win-x64.msi)** · **[Download the portable ZIP](https://github.com/jsculli0n/llano-ultra-control/releases/download/v1.2.0/LlanoUltraControl-1.2.0-win-x64-portable.zip)** · [Release notes and checksums](https://github.com/jsculli0n/llano-ultra-control/releases/latest)

If the .NET 10 Desktop Runtime (x64) is already installed, use the [small portable ZIP](https://github.com/jsculli0n/llano-ultra-control/releases/download/v1.2.0/LlanoUltraControl-1.2.0-win-x64-portable-small.zip).

**Cooler not recognised?** [Run the USB check and submit your HID report](#submit-a-hid-report) to help us identify other V12 Ultra revisions.

![Cooling tab in the Ember Red theme with the speed gauge, CPU and GPU temperatures, cooling modes and history chart](docs/images/cooling.png)

## Features

| Feature | What you can do |
| --- | --- |
| **Fan control** | Choose Quiet, Balanced, Boost, or a fixed manual speed, in the app or from its notification area icon. Quiet starts at 300 RPM under light load. Moving the cooler’s dial pauses software control. |
| **Custom curves** | Start from a preset and tune the RPM at each temperature. Use a shared curve or separate CPU and GPU curves, and test them before applying. |
| **Cooling history** | Compare cooler RPM with CPU and GPU temperatures over a selectable window from 60 seconds to 24 hours. |
| **Sensors and desktop overlay** | View available component readings and choose which stats stay visible on the desktop, including CPU and GPU load, temperature and clock, power, memory usage, FPS and cooler RPM. Adjust position, size, opacity and theme colours. |
| **RGB lighting** | Preview effects, customise colours and brightness, and save your own lighting presets. |
| **Automation** | Switch cooling for a game or on battery, limit noise at night, and get an alert when the laptop stays too hot. |
| **Shortcuts** | Change mode, pause cooling or toggle the overlay from any program. |
| **Themes** | Switch between Ember Red, Violet, Ice Blue and Graphite. |
| **Power and startup** | Launch in the notification area at sign-in, optionally resume cooling, and turn the pad off at Windows shutdown and back on at sign-in. |

![Click-through stats overlay showing simulated FPS, GPU, CPU, memory and cooler speed readings](docs/images/stats-overlay.png)

<details>
<summary>Screenshots of the other tabs</summary>

![Lighting tab with preset tiles, effect and colour options, and a preview of the cooler](docs/images/lighting.png)

![Sensors tab with CPU and GPU temperatures above a searchable table of readings](docs/images/sensors.png)

![Custom curves tab with an editable temperature-to-RPM chart, its points and the profile options](docs/images/custom-curves.png)

![Settings tab with theme tiles and startup options](docs/images/settings.png)

</details>

## Get started

1. Install the MSI or extract the portable ZIP and run `LlanoUltraControl.exe`. The MSI adds Start menu and optional desktop shortcuts.
2. Connect the cooler’s power adapter and USB data cable, then turn the cooler on.
3. Open **Cooling**, choose a mode, and select **Apply**.

With the MSI installation, enable **Sensor and FPS access** in **Settings → General** and approve once in Windows to access supported CPU sensors and foreground-app FPS on demand. Temperature availability depends on your hardware and sensor drivers. Automatic presets require a readable CPU temperature. Manual speed, lighting, and power are available over USB.

**Verified cooler:** V12 Ultra revision `1601` (USB ID `374A:B101`). The screenshots use sample readings in simulation. Llano Ultra Control is an independent project. It controls the external cooling pad while Windows and your laptop manage the internal fans and thermal protection.

## Submit a HID report

If your V12 Ultra appears disconnected or shows an unverified revision, use version **1.0.12 or later** to see which USB interfaces Windows detects.

1. Open **Settings → Cooler & USB**. Eject any storage connected to the cooler’s hub and unplug its peripherals.
2. Leave the power adapter connected. Unplug the cooler’s USB data cable from your PC and select **Start USB check**.
3. Reconnect only that cable, wait a few seconds and select **Check connected cooler**. If nothing appears, select **Check again**.
4. Select **Copy USB report**. [Open a cooler compatibility issue](https://github.com/jsculli0n/llano-ultra-control/issues/new?template=hid-report.yml), paste the report and add the model printed on your cooler. Even a “No new HID interfaces” result is useful.

**Review before posting.** GitHub issues are public. The check excludes serial numbers and device paths, but other devices connected during the check may appear. Leave out unrelated devices, serial numbers and personal information. Nothing is uploaded automatically.

The report helps us compare USB IDs, hardware revisions, HID usages and report sizes. New layouts need verification before fan, lighting or power controls can be enabled.

## Help and source code

- [User guide](docs/user-guide.md) for setup, controls, USB troubleshooting and download verification
- [Build from source](docs/build.md) for build commands and hardware checks
- [Architecture](docs/architecture.md) for how the code fits together
- [Report an issue](https://github.com/jsculli0n/llano-ultra-control/issues/new) with your app version, cooler revision and steps to reproduce

[MIT licence](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)
