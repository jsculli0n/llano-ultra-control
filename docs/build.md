# Build from source

Use Windows 11 x64 and the latest serviced [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Self-contained builds ship the .NET and Windows Desktop runtimes selected by that SDK.

```powershell
.\build.cmd
.\build.cmd --portable
.\build.cmd --portable-small
.\build.cmd --installer
.\build.cmd --release
```

| Command | Output |
| --- | --- |
| `.\build.cmd` | Builds the app and runs the controller, settings, history, USB protocol, and FPS parsing checks. |
| `.\build.cmd --portable` | Publishes a self-contained build in `artifacts\publish`. |
| `.\build.cmd --portable-small` | Publishes in `artifacts\publish-small` for machines with the .NET 10 Desktop Runtime (x64). |
| `.\build.cmd --installer` | Also builds the MSI with WiX. |
| `.\build.cmd --release` | Packages both ZIP variants, the MSI, notices, and checksums in `artifacts\release-<version>`. |

Run `.\artifacts\publish\LlanoUltraControl.exe --demo` to use simulation. Set `LLANO_PUBLISH_DIR` to publish into a different folder.

The installer build compiles the native Windows launcher using a pinned llvm-mingw toolchain. The first installer build verifies the download against SHA-256 and caches it in `.native-tools`. The standard app build and the portable ZIP build use the .NET SDK alone.

## Automated checks

Each pull request and each push to `main` builds the app and the MSI on Windows with GitHub Actions. The workflow then upgrades from a published release, starts the app in simulation and uninstalls it. `tests/Installer/Check-Msi.ps1` runs only there because it removes the installed app and its settings. The runner has no cooler, so hardware checks stay manual.

CI treats build warnings as errors, including a high or critical advisory for a dependency. If an advisory appears for a package you can't update yet, review it and add a `NuGetAuditSuppress` item with the reason.

## Dependency checks

Restore audits direct and transitive NuGet packages. Run these checks before packaging.

```powershell
dotnet package list --project src/Llano.App/Llano.App.csproj --include-transitive --vulnerable
dotnet package list --project installer/Llano.Installer.wixproj --include-transitive --vulnerable
dotnet package list --project installer/RemovePreferences/RemovePreferences.csproj --include-transitive --vulnerable
```

PresentMon is downloaded separately. Packaging verifies the executable and licence against their pinned SHA-256 values.

Portable and installer builds copy HidSharp's licence from the version in the published dependency manifest. Self-contained builds also copy the licences and available notices from the matching .NET and Windows Desktop runtime packs.

## Hardware checks

```powershell
dotnet run --project tests/Llano.Checks -- --probe
dotnet run --project tests/Llano.Checks -- --listen
```

These commands are read-only. See the [architecture](architecture.md), [USB protocol](usb-protocol.md) and [release verification checklist](release-verification.md).
