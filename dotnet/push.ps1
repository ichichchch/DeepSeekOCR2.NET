param(
  [string]$Version = "",
  [string]$Source = "https://api.nuget.org/v3/index.json",
  [string]$ApiKey = $env:NUGET_API_KEY,
  [bool]$IncludeBundled = $true,
  [switch]$UnlistInternal,
  [switch]$DryRun
)

$ErrorActionPreference = "Stop"

Push-Location $PSScriptRoot
try {

if (-not $DryRun -and [string]::IsNullOrWhiteSpace($ApiKey)) {
  throw "ApiKey is required. Pass -ApiKey or set NUGET_API_KEY. If you used system/user environment variables (or setx), restart the terminal/VS; for the current PowerShell session: `$env:NUGET_API_KEY='...'."
}

$packages = Get-ChildItem -Path ".\artifacts\DeepSeek.OCR2*.nupkg" -ErrorAction SilentlyContinue | Where-Object {
  ($IncludeBundled -or $_.Name -notlike "DeepSeek.OCR2.Bundled.*") -and
  $_.Name -notlike "DeepSeek.OCR2.Full.*" -and
  ([string]::IsNullOrWhiteSpace($Version) -or $_.Name -like "*.$Version.nupkg")
}

$verifyScript = Join-Path $PSScriptRoot "verify-nupkg-content.ps1"

foreach ($pkg in $packages) {
  & $verifyScript -NupkgPath $pkg.FullName
  if ($DryRun) {
    Write-Output ("PUSH " + $pkg.Name)
  }
  else {
    dotnet nuget push $pkg.FullName --api-key $ApiKey --source $Source --skip-duplicate
    if ($LASTEXITCODE -ne 0) {
      throw ("dotnet nuget push failed: " + $pkg.Name)
    }
  }
}

$snupkgs = Get-ChildItem -Path ".\artifacts\DeepSeek.OCR2*.snupkg" -ErrorAction SilentlyContinue | Where-Object {
  ([string]::IsNullOrWhiteSpace($Version) -or $_.Name -like "*.$Version.snupkg")
}
foreach ($pkg in $snupkgs) {
  if ($DryRun) {
    Write-Output ("PUSH " + $pkg.Name)
  }
  else {
    dotnet nuget push $pkg.FullName --api-key $ApiKey --source $Source --skip-duplicate
    if ($LASTEXITCODE -ne 0) {
      throw ("dotnet nuget push failed: " + $pkg.Name)
    }
  }
}

if ($UnlistInternal) {
  if ([string]::IsNullOrWhiteSpace($Version)) {
    throw "Version is required for -UnlistInternal. Pass -Version or use publish-nuget.ps1."
  }
  $ids = @(
    "DeepSeek.OCR2.Core",
    "DeepSeek.OCR2.Assets.Python.win-x64",
    "DeepSeek.OCR2.Assets.Wheels.win-x64",
    "DeepSeek.OCR2.Assets.Model"
  )
  foreach ($id in $ids) {
    if ($DryRun) {
      Write-Output ("UNLIST " + $id + " " + $Version)
    }
    else {
      dotnet nuget delete $id $Version --api-key $ApiKey --source $Source --non-interactive
      if ($LASTEXITCODE -ne 0) {
        Write-Warning ("UNLIST failed (likely missing 'Unlist' permission or not an owner): " + $id + " " + $Version)
      }
    }
  }
}

}
finally {
  Pop-Location
}
