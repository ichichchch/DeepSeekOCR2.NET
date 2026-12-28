param(
  [string]$Version,
  [string]$Source = "https://api.nuget.org/v3/index.json",
  [string]$ApiKey = $env:NUGET_API_KEY,
  [switch]$UnlistInternal,
  [bool]$IncludeBundled = $true,
  [switch]$PackPlaceholderAssets,
  [string[]]$PackageIds = @("DeepSeek.OCR2.Core"),
  [switch]$AllPackages,
  [switch]$DryRun
)

$ErrorActionPreference = "Stop"

Push-Location $PSScriptRoot
try {

if ([string]::IsNullOrWhiteSpace($Version)) {
  $pkg = Get-ChildItem -Path ".\artifacts\DeepSeek.OCR2*.nupkg" -ErrorAction SilentlyContinue | ForEach-Object {
    $m = [regex]::Match($_.Name, '^DeepSeek\.OCR2(?:\.[A-Za-z0-9\-\.]+)?\.([0-9]+\.[0-9]+\.[0-9]+)\.nupkg$')
    if ($m.Success) {
      [pscustomobject]@{ SemVer = [version]$m.Groups[1].Value }
    }
  } | Sort-Object SemVer -Descending | Select-Object -First 1
  if ($pkg) {
    $Version = $pkg.SemVer.ToString()
  }
}

if ([string]::IsNullOrWhiteSpace($Version)) {
  [xml]$props = Get-Content (Join-Path $PSScriptRoot "Directory.Build.props")
  foreach ($pg in $props.Project.PropertyGroup) {
    if ($pg.DeepSeekOcr2Version) {
      $Version = [string]$pg.DeepSeekOcr2Version
      break
    }
  }
}

if ([string]::IsNullOrWhiteSpace($Version)) {
  throw "Version is required. Pass -Version <x.y.z> or set DeepSeekOcr2Version in dotnet/Directory.Build.props."
}

if (-not $DryRun -and [string]::IsNullOrWhiteSpace($ApiKey)) {
  throw "ApiKey is required. Pass -ApiKey or set NUGET_API_KEY. If you used system/user environment variables (or setx), restart the terminal/VS; for current PowerShell session: `$env:NUGET_API_KEY='...`."
}

if ($AllPackages) {
  $PackageIds = @()
}

$packArgs = @("-Configuration", "Release", "-Output", "artifacts", "-Version", $Version)
if ($AllPackages) {
  if ($IncludeBundled) { $packArgs += "-PackBundled" }
  if ($PackPlaceholderAssets) { $packArgs += "-PackPlaceholderAssets" }
}
else {
  $packArgs += @("-SkipAssets", "-SkipMeta")
}
& .\pack.ps1 @packArgs

$pushArgs = @{
  Version = $Version
  Source = $Source
  ApiKey = $ApiKey
  IncludeBundled = $IncludeBundled
  DryRun = $DryRun
  UnlistInternal = [bool]$UnlistInternal
  PackageIds = $PackageIds
}
& .\push.ps1 @pushArgs

}
finally {
  Pop-Location
}
