param(
  [Parameter(Mandatory = $true)]
  [string]$NupkgPath
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $NupkgPath)) {
  throw "Package not found: $NupkgPath"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem

$zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path $NupkgPath).Path)
try {
  $nuspecEntry = $zip.Entries | Where-Object { $_.FullName -like "*.nuspec" } | Select-Object -First 1
  if ($null -eq $nuspecEntry) {
    throw "No .nuspec entry found in $NupkgPath"
  }

  $reader = New-Object System.IO.StreamReader($nuspecEntry.Open())
  try {
    [xml]$nuspec = $reader.ReadToEnd()
  }
  finally {
    $reader.Dispose()
  }

  $description = [string]$nuspec.package.metadata.description
  $hasContentFiles = $null -ne ($zip.Entries |
    Where-Object { $_.FullName -like "contentFiles/*" } |
    Select-Object -First 1)
  # Asset files are the ones copied into the consuming project's output under
  # DeepSeek.OCR2/bundled; templates and other content files do not count.
  $hasAssetContent = $null -ne ($zip.Entries |
    Where-Object { $_.FullName -match "(?i)DeepSeek\.OCR2/bundled/" } |
    Select-Object -First 1)

  $declaresIncluded = $description -match "(?im)^\s*Asset content:\s*included\b"
  $declaresExcluded = $description -match "(?im)^\s*Asset content:\s*not included\b"

  if ($declaresIncluded -and -not $hasAssetContent) {
    throw ("Description declares included asset content but the package ships no asset files: " + $NupkgPath + "`n" +
      "Pack with prepared assets (bundle\prepare-bundled-assets.ps1), or declare the absence with an 'Asset content: not included' line.")
  }
  if ($declaresExcluded -and $hasAssetContent) {
    throw ("Description declares no asset content but the package ships asset files: " + $NupkgPath + "`n" +
      "Drop the 'Asset content: not included' line and describe what the package ships.")
  }
  if (-not $declaresIncluded -and -not $declaresExcluded -and $description -match "bundl" -and -not $hasContentFiles) {
    throw ("Description claims bundled content but the package contains no contentFiles entries (empty shell): " + $NupkgPath + "`n" +
      "Rebuild with prepared assets (bundle\prepare-bundled-assets.ps1), or pack an explicit placeholder whose description does not claim bundled content.")
  }

  Write-Output ("VERIFY OK: " + (Split-Path $NupkgPath -Leaf))
}
finally {
  $zip.Dispose()
}
