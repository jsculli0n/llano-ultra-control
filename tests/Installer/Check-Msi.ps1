# Installs, upgrades and removes the app on a disposable CI machine. It deletes saved preferences.
param(
    [Parameter(Mandatory)][string]$Msi,
    [Parameter(Mandatory)][version]$Version,
    [Parameter(Mandatory)][string]$LogDirectory
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Run this only on a disposable CI machine. It removes the installed app and its settings.' }

$Msi = (Resolve-Path -LiteralPath $Msi).Path
New-Item -ItemType Directory -Path $LogDirectory -Force | Out-Null
$LogDirectory = (Resolve-Path -LiteralPath $LogDirectory).Path
$installed = Join-Path $env:ProgramFiles 'Llano Ultra Control'
$data = Join-Path $env:LOCALAPPDATA 'LlanoUltraControl'
$settings = Join-Path $data 'settings.json'
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$tasks = "LlanoUltraControl-$sid", "LlanoUltraControl-Telemetry-$sid"

function Assert([bool]$condition, [string]$message) {
    if (!$condition) { throw "MSI check failed: $message" }
    Write-Output "ok  $message"
}

function Invoke-Msi([string]$action, [string]$package, [string]$log) {
    $process = Start-Process msiexec.exe -Wait -PassThru -ArgumentList $action, "`"$package`"", '/qn', '/norestart', '/l*v', "`"$(Join-Path $LogDirectory $log)`""
    if ($process.ExitCode -ne 0) { throw "msiexec $action returned $($process.ExitCode). See $log." }
}

function Test-App([string]$label) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    Start-Process (Join-Path $installed 'LlanoUltraControl.exe') -ArgumentList '--demo'
    $app = $null
    while ($timer.Elapsed.TotalSeconds -lt 40) {
        $app = Get-Process 'LlanoUltraControl.App' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($app -and $app.MainWindowHandle -ne 0) { break }
        Start-Sleep -Milliseconds 50
    }
    Assert ($app -and $app.MainWindowTitle -eq 'Llano Ultra Control') "$label opens its window in simulation"
    Write-Output ('    Window after {0:N1} s' -f $timer.Elapsed.TotalSeconds)
    Start-Sleep -Seconds 8
    $app.Refresh()
    Assert (!$app.HasExited) "$label keeps running"
    Write-Output ('    Working set {0:N0} MB, private {1:N0} MB, CPU {2:N1} s' -f ($app.WorkingSet64 / 1MB), ($app.PrivateMemorySize64 / 1MB), $app.TotalProcessorTime.TotalSeconds)
    Stop-Process -Id $app.Id -Force
    $app.WaitForExit()
    Start-Sleep -Seconds 1
}

# Upgrade from a published release, so saved preferences and removed files are covered.
$previous = Join-Path $LogDirectory 'previous.msi'
Invoke-WebRequest -UseBasicParsing -TimeoutSec 120 -OutFile $previous -Uri 'https://github.com/jsculli0n/llano-ultra-control/releases/download/v1.0.12/LlanoUltraControl-1.0.12-win-x64.msi'
Assert ((Get-FileHash -LiteralPath $previous -Algorithm SHA256).Hash -eq 'DB3811AD21CE630362D8CB7D219E60AF114D71D39EE983D2E7BEF4A14E1B883D') 'previous release matches its checksum'
Invoke-Msi '/i' $previous 'install-previous.log'
Remove-Item -LiteralPath $previous
Test-App 'Version 1.0.12'

New-Item -ItemType Directory -Path $data -Force | Out-Null
$saved = '{"Version":1,"Profiles":[{"Name":"Upgrade check"}],"SelectedProfile":"Upgrade check","ManualRpm":1400}'
[IO.File]::WriteAllText($settings, $saved)
$launcher = Join-Path $installed 'LlanoUltraControl.exe'
foreach ($entry in @(@{ Name = $tasks[0]; Argument = '--tray' }, @{ Name = $tasks[1]; Argument = '--telemetry-helper' })) {
    Register-ScheduledTask -TaskName $entry.Name -Action (New-ScheduledTaskAction -Execute $launcher -Argument $entry.Argument) | Out-Null
}

Invoke-Msi '/i' $Msi 'upgrade.log'
$products = @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq 'Llano Ultra Control' })
Assert ($products.Count -eq 1 -and [version]$products[0].DisplayVersion -eq $Version) "one installed product, version $Version"
Assert ([IO.File]::ReadAllText($settings) -eq $saved) 'upgrade preserves saved settings'
foreach ($task in $tasks) { Assert ([bool](Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue)) "upgrade preserves $($task -replace 'S-1-.*', '<user>')" }
foreach ($file in 'LlanoUltraControl.App.exe', 'PresentMon.exe', 'docs\user-guide.md', 'HidSharp-LICENSE') {
    Assert ([bool](Get-ChildItem -Path (Join-Path $installed "$file*") -ErrorAction SilentlyContinue)) "installed $file"
}
Assert (!(Test-Path -LiteralPath (Join-Path $installed 'de'))) 'upgrade removes unused translations'
$shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'Llano Ultra Control.lnk'
Assert (Test-Path -LiteralPath $shortcut) 'Start menu shortcut exists'
Test-App "Version $Version"
Assert (!(Test-Path -LiteralPath (Join-Path $data 'last-crash.txt'))) 'no crash report'

Invoke-Msi '/x' $Msi 'uninstall.log'
Assert (!(Test-Path -LiteralPath $installed)) 'uninstall removes the app folder'
Assert (!(Test-Path -LiteralPath $shortcut)) 'uninstall removes the shortcut'
Assert (!(Test-Path -LiteralPath $settings)) 'uninstall removes saved settings'
foreach ($task in $tasks) { Assert (!(Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue)) "uninstall removes $($task -replace 'S-1-.*', '<user>')" }
Write-Output 'MSI install, upgrade, launch and uninstall checks passed.'
