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

  if ($description -match "bundl" -and -not $hasContentFiles) {
    throw ("Description claims bundled content but the package contains no contentFiles entries (empty shell): " + $NupkgPath + "`n" +
      "Rebuild with prepared assets (bundle\prepare-bundled-assets.ps1), or pack an explicit placeholder whose description does not claim bundled content.")
  }

  Write-Output ("VERIFY OK: " + (Split-Path $NupkgPath -Leaf))
}
finally {
  $zip.Dispose()
}
