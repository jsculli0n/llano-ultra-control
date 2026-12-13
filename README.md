# Llano Ultra Control

An open-source, lightweight alternative to Myth.cool for the Llano V12 Ultra cooling pad. Control the external fan and RGB lighting over USB, see how cooling responds to CPU and GPU temperatures, and keep an eye on performance with a compact desktop overlay.

**[Download the Windows MSI](https://github.com/jsculli0n/llano-ultra-control/releases/download/v1.0.12/LlanoUltraControl-1.0.12-win-x64.msi)** · **[Download the portable ZIP](https://github.com/jsculli0n/llano-ultra-control/releases/download/v1.0.12/LlanoUltraControl-1.0.12-win-x64-portable.zip)** · [Release notes and checksums](https://github.com/jsculli0n/llano-ultra-control/releases/latest)

If the .NET 10 Desktop Runtime (x64) is already installed, use the [small portable ZIP](https://github.com/jsculli0n/llano-ultra-control/releases/download/v1.0.12/LlanoUltraControl-1.0.12-win-x64-portable-small.zip).

**Cooler not recognised?** [Run the USB check and submit your HID report](#submit-a-hid-report) to help us identify other V12 Ultra revisions.

![Cooling dashboard in Ember Red with the Balanced preset, cooler RPM, CPU and GPU temperatures, and cooling history](docs/images/cooling.png)

## Features

| Feature | What you can do |
| --- | --- |
| **Fan control** | Choose Quiet, Balanced, Boost, or a fixed manual speed. Quiet starts at 300 RPM under light load. Moving the cooler’s dial pauses software control. |
| **Custom curves** | Start from a preset and tune the RPM at each temperature. Use a shared curve or separate CPU and GPU curves, and test them before applying. |
| **Cooling history** | Compare cooler RPM with CPU and GPU temperatures over a selectable window from 60 seconds to 24 hours. |
| **Sensors and desktop overlay** | View available component readings and choose which stats stay visible on the desktop, including CPU and GPU load, temperature and clock, memory usage, FPS and cooler RPM. Adjust position, size, opacity and theme colours. |
| **RGB lighting** | Preview effects, customise colours and brightness, and save your own lighting presets. |
| **Power and startup** | Launch in the notification area at sign-in, optionally resume cooling, and turn the pad off at Windows shutdown and back on at sign-in. |

![Click-through stats overlay showing simulated FPS, GPU, CPU, memory and cooler speed readings](docs/images/stats-overlay.png)

<details>
<summary>Custom curves and RGB lighting screenshots</summary>

![Custom Curves tab showing an editable temperature-to-RPM curve](docs/images/custom-curves.png)

![Lighting tab with the colour and effect preview and lighting presets](docs/images/lighting.png)

</details>

## Get started

1. Install the MSI or extract the portable ZIP and run `LlanoUltraControl.exe`. The MSI adds Start menu and optional desktop shortcuts.
2. Connect the cooler’s power adapter and USB data cable, then turn the cooler on.
3. Open **Cooling**, choose a mode, and select **Apply**.

With the MSI installation, select **Settings → General → Enable sensor and FPS access** and approve once in Windows to access supported CPU sensors and foreground-app FPS on demand. Temperature availability depends on your hardware and sensor drivers. Automatic presets require a readable CPU temperature. Manual speed, lighting, and power are available over USB.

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
- [Report an issue](https://github.com/jsculli0n/llano-ultra-control/issues/new) with your app version, cooler revision and steps to reproduce

[MIT licence](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)
