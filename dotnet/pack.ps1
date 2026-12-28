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
  [switch]$SkipMeta,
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
  $bundleScript = Join-Path $PSScriptRoot "bundle\prepare-bundled-assets.ps1"
  & $bundleScript -PythonVersion $PythonVersion -TorchPreset $TorchPreset -ModelId $ModelId -SkipTorch:$SkipTorch -SkipModel:$SkipModel
  if (-not $?) {
    throw "prepare-bundled-assets.ps1 failed"
  }
}

$packCommonArgs = @("-c", $Configuration, "-o", ".\$Output")
if ($FastPack) {
  $packCommonArgs += @("-p:NoPackageAnalysis=true", "-p:PackageCompressionLevel=NoCompression")
}
if (-not [string]::IsNullOrWhiteSpace($Version)) {
  $packCommonArgs += "-p:Version=$Version"
}

$projects = @(".\src\DeepSeek.OCR2\DeepSeek.OCR2.csproj")
if ($PackBundled) {
  $bundledDir = ".\src\DeepSeek.OCR2\Bundled"
  if (-not (Test-Path $bundledDir) -or -not (Get-ChildItem $bundledDir -Recurse -File | Select-Object -First 1)) {
    throw "PackBundled requires assets under $bundledDir (run bundle\prepare-bundled-assets.ps1 first); refusing to pack an empty shell package."
  }
  $projects += ".\src\DeepSeek.OCR2.Bundled\DeepSeek.OCR2.Bundled.csproj"
}
if (-not ($SkipAssets -or $SkipAssetsPython)) {
  $projects += ".\src\DeepSeek.OCR2.Assets.Python.win-x64\DeepSeek.OCR2.Assets.Python.win-x64.csproj"
}
if (-not ($SkipAssets -or $SkipAssetsWheels)) {
  $projects += ".\src\DeepSeek.OCR2.Assets.Wheels.win-x64\DeepSeek.OCR2.Assets.Wheels.win-x64.csproj"
}
if (-not ($SkipAssets -or $SkipAssetsModel)) {
  $projects += ".\src\DeepSeek.OCR2.Assets.Model\DeepSeek.OCR2.Assets.Model.csproj"
}
if (-not $SkipMeta) {
  $projects += ".\src\DeepSeek.OCR2.Meta\DeepSeek.OCR2.Meta.csproj"
}

foreach ($proj in $projects) {
  dotnet pack $proj @packCommonArgs
  if ($LASTEXITCODE -ne 0) {
    throw "dotnet pack failed: $proj (exit $LASTEXITCODE)"
  }
}

}
finally {
  Pop-Location
}
