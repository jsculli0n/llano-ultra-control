param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidateSet('true', 'false')][string]$SelfContained
)

$ErrorActionPreference = 'Stop'
$manifest = Get-Content -LiteralPath (Join-Path $Destination 'LlanoUltraControl.deps.json') -Raw | ConvertFrom-Json
$libraries = $manifest.libraries.PSObject.Properties.Name

function Copy-PackageNotices([string]$package, [string]$label, [string]$prefix) {
    $entries = @($libraries | Where-Object { $_.StartsWith("$prefix$package/", [StringComparison]::OrdinalIgnoreCase) })
    if ($entries.Count -ne 1) { throw "Expected one version of $package in the published dependency manifest." }
    $version = $entries[0].Split('/')[1]
    $directory = Join-Path $env:NUGET_PACKAGES (Join-Path $package.ToLowerInvariant() $version)
    $files = Get-ChildItem -LiteralPath $directory -File
    if (!($files | Where-Object Name -Match '^LICENSE(\.txt)?$')) { throw "Missing licence in $directory." }
    foreach ($notice in $files | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$') {
        Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $Destination "$label-$($notice.Name)")
    }
}

Copy-PackageNotices 'HidSharp' 'HidSharp' ''
if ($SelfContained -eq 'true') {
    Copy-PackageNotices 'Microsoft.NETCore.App.Runtime.win-x64' 'NETRuntime' 'runtimepack.'
    Copy-PackageNotices 'Microsoft.WindowsDesktop.App.Runtime.win-x64' 'WindowsDesktop' 'runtimepack.'
}
