param(
  [string]$Configuration = "Release",
  [string]$Output = "artifacts",
  [string]$Version = "",
  [switch]$PrepareBundledAssets,
  [switch]$PackBundled,
  [switch]$FastPack,
  [switch]$SkipAssets,
  [switch]$SkipAssetsPython,
  [switch]$SkipAssetsWheels,
  [switch]$SkipAssetsModel,
  [switch]$SkipLinuxAssets,
  [switch]$SkipMeta,
  [switch]$PackPlaceholderAssets,
  [switch]$ForcePlaceholderContent,
  [string]$PythonVersion = "3.10.11",
  [ValidateSet("cpu","cu118")]
  [string]$TorchPreset = "cpu",
  [string]$ModelId = "deepseek-ai/DeepSeek-OCR-2",
  [switch]$SkipTorch,
  [switch]$SkipModel
)

$ErrorActionPreference = "Stop"

Push-Location $PSScriptRoot
try {

if ($PrepareBundledAssets) {
  $bundleScript = Join-Path $PSScriptRoot "bundle/prepare-bundled-assets.ps1"
  & $bundleScript -PythonVersion $PythonVersion -TorchPreset $TorchPreset -ModelId $ModelId -SkipTorch:$SkipTorch -SkipModel:$SkipModel
  if (-not $?) {
    throw "prepare-bundled-assets.ps1 failed"
  }
}

$packCommonArgs = @("-c", $Configuration, "-o", "$Output")
if ($FastPack) {
  $packCommonArgs += @("-p:NoPackageAnalysis=true", "-p:PackageCompressionLevel=NoCompression")
}
if (-not [string]::IsNullOrWhiteSpace($Version)) {
  $packCommonArgs += "-p:Version=$Version"
}

$projects = @(
  @{ Path = "src/DeepSeek.OCR2/DeepSeek.OCR2.csproj"; ExtraArgs = @() }
)
$stale = Get-ChildItem -Path "$Output/DeepSeek.OCR2*.nupkg", "$Output/DeepSeek.OCR2*.snupkg" -ErrorAction SilentlyContinue
foreach ($file in $stale) {
  Write-Warning ("Removing stale package from output folder: " + $file.Name)
  Remove-Item $file.FullName -Force
}
if ($PackBundled) {
  $bundledDir = "src/DeepSeek.OCR2/Bundled"
  $bundledProjects = @(
    @{ Project = "src/DeepSeek.OCR2.Bundled/DeepSeek.OCR2.Bundled.csproj";
       Rid = "win-x64" },
    @{ Project = "src/DeepSeek.OCR2.Bundled.linux-x64/DeepSeek.OCR2.Bundled.linux-x64.csproj";
       Rid = "linux-x64" }
  )
  if ($SkipLinuxAssets) {
    $bundledProjects = @($bundledProjects | Where-Object { $_.Rid -eq "win-x64" })
  }
  foreach ($bundled in $bundledProjects) {
    $ridDir = $bundled.Rid
    $hasBundledAssets = (Test-Path $bundledDir) -and
      ($null -ne (Get-ChildItem (Join-Path $bundledDir "python/$ridDir") -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1))
    if ($hasBundledAssets -and -not $ForcePlaceholderContent) {
      $projects += @{ Path = $bundled.Project; ExtraArgs = @("-p:DeepSeekOcr2HasAssetContent=true") }
    }
    elseif ($PackPlaceholderAssets -or $ForcePlaceholderContent) {
      Write-Warning ("Packing placeholder without asset content: {0} (the package description will state that no content is included)" -f $bundled.Project)
      $projects += @{ Path = $bundled.Project; ExtraArgs = @("-p:DeepSeekOcr2HasAssetContent=false") }
    }
    else {
      throw "PackBundled requires assets under $bundledDir (run bundle/prepare-bundled-assets.ps1 first); refusing to pack an empty shell package."
    }
  }
}
$assetProjects = @(
  @{ Project = "src/DeepSeek.OCR2.Assets.Python.win-x64/DeepSeek.OCR2.Assets.Python.win-x64.csproj";
     AssetDir = "src/DeepSeek.OCR2/Bundled/python/win-x64";
     Skipped = [bool]($SkipAssets -or $SkipAssetsPython) },
  @{ Project = "src/DeepSeek.OCR2.Assets.Wheels.win-x64/DeepSeek.OCR2.Assets.Wheels.win-x64.csproj";
     AssetDir = "src/DeepSeek.OCR2/Bundled/wheels/win-x64";
     Skipped = [bool]($SkipAssets -or $SkipAssetsWheels) },
  @{ Project = "src/DeepSeek.OCR2.Assets.Python.linux-x64/DeepSeek.OCR2.Assets.Python.linux-x64.csproj";
     AssetDir = "src/DeepSeek.OCR2/Bundled/python/linux-x64";
     Skipped = [bool]($SkipAssets -or $SkipAssetsPython -or $SkipLinuxAssets) },
  @{ Project = "src/DeepSeek.OCR2.Assets.Wheels.linux-x64/DeepSeek.OCR2.Assets.Wheels.linux-x64.csproj";
     AssetDir = "src/DeepSeek.OCR2/Bundled/wheels/linux-x64";
     Skipped = [bool]($SkipAssets -or $SkipAssetsWheels -or $SkipLinuxAssets) },
  @{ Project = "src/DeepSeek.OCR2.Assets.Model/DeepSeek.OCR2.Assets.Model.csproj";
     AssetDir = "src/DeepSeek.OCR2/Bundled/models/DeepSeek-OCR-2";
     Skipped = [bool]($SkipAssets -or $SkipAssetsModel) }
)
foreach ($asset in $assetProjects) {
  if ($asset.Skipped) { continue }
  $hasAssets = (Test-Path $asset.AssetDir) -and
    ($null -ne (Get-ChildItem $asset.AssetDir -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1))
  if (-not $hasAssets -and -not $PackPlaceholderAssets -and -not $ForcePlaceholderContent) {
    throw ("Assets project requires content under {0}. Run bundle/prepare-bundled-assets.ps1 first, pass -SkipAssets* to omit it, or pass -PackPlaceholderAssets to ship an explicit placeholder. Refusing to pack an empty shell package: {1}" -f $asset.AssetDir, $asset.Project)
  }
  $contentFlag = if ($hasAssets -and -not $ForcePlaceholderContent) { "true" } else { "false" }
  if ($contentFlag -eq "false") {
    Write-Warning ("Packing placeholder without asset content: {0} (the package description will state that no content is included)" -f $asset.Project)
  }
  $projects += @{ Path = $asset.Project; ExtraArgs = @("-p:DeepSeekOcr2HasAssetContent=$contentFlag") }
}
if (-not $SkipMeta) {
  $skippedAssets = @($assetProjects | Where-Object { $_.Skipped } | ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_.Project) })
  if ($skippedAssets.Count -gt 0) {
    throw ("The meta package depends on every asset package, so it cannot be packed while these are skipped: " + ($skippedAssets -join ", ") + ". Add -SkipMeta as well, or drop the -SkipAssets* switches.")
  }
  $projects += @{ Path = "src/DeepSeek.OCR2.Meta/DeepSeek.OCR2.Meta.csproj"; ExtraArgs = @() }
}

foreach ($proj in $projects) {
  $packArgs = @($proj.Path) + $packCommonArgs + $proj.ExtraArgs
  dotnet pack @packArgs
  if ($LASTEXITCODE -ne 0) {
    throw "dotnet pack failed: $($proj.Path) (exit $LASTEXITCODE)"
  }
}

$verifyScript = Join-Path $PSScriptRoot "verify-nupkg-content.ps1"
foreach ($nupkg in (Get-ChildItem -Path "$Output/DeepSeek.OCR2*.nupkg" -ErrorAction SilentlyContinue)) {
  & $verifyScript -NupkgPath $nupkg.FullName
}

}
finally {
  Pop-Location
}
