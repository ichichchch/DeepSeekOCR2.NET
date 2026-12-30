param(
  [string]$PythonVersion = "3.10.11",
  [ValidateSet("win-x64","linux-x64")]
  [string]$Rid = "win-x64",
  [ValidateSet("cpu","cu118")]
  [string]$TorchPreset = "cpu",
  [string]$ModelId = "deepseek-ai/DeepSeek-OCR-2",
  [string]$OutputDir = "src\\DeepSeek.OCR2\\Bundled",
  [switch]$SkipTorch,
  [switch]$SkipModel
)

$ErrorActionPreference = "Stop"

# python-build-standalone release used for the linux-x64 portable runtime.
$PbsVersion = "3.12.16"
$PbsTag = "20261215"

function Write-Utf8NoBom {
  param([string]$Path, [string]$Content)
  # A BOM in a ._pth file corrupts its first path entry, which breaks the
  # embedded interpreter ("No module named 'encodings'"), so write raw UTF-8.
  [System.IO.File]::WriteAllText($Path, $Content, (New-Object System.Text.UTF8Encoding($false)))
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$out = [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutputDir))
New-Item -ItemType Directory -Force -Path $out | Out-Null

if ($Rid -eq "linux-x64") {
  # Windows tar.exe cannot create symlinks, so the linux runtime is prepared
  # inside a Docker Linux container (which also replaces the symlinked
  # interpreter entry points with real files, because NuGet restore does not
  # preserve symlinks either).
  $effectivePythonVersion = if ($PythonVersion -eq "3.10.11") { $PbsVersion } else { $PythonVersion }

  & docker version *> $null
  if ($LASTEXITCODE -ne 0) {
    throw "Preparing linux-x64 assets requires a running Docker daemon (Windows tar.exe cannot create the symlinks of the python-build-standalone archive). Start Docker Desktop and retry."
  }

  $pythonDir = Join-Path $out ("python\\$Rid\\$effectivePythonVersion")
  $wheelsDir = Join-Path $out ("wheels\\$Rid")
  $modelDir = Join-Path $out ("models\\DeepSeek-OCR-2")
  New-Item -ItemType Directory -Force -Path $pythonDir, $wheelsDir, $modelDir | Out-Null

  $containerPython = "/repo/dotnet/src/DeepSeek.OCR2/Bundled/python/$Rid/$effectivePythonVersion/bin/python3"

  $pythonExe = Join-Path $pythonDir "bin\\python3"
  $pythonBinName = "python" + $effectivePythonVersion.Substring(0, $effectivePythonVersion.LastIndexOf('.'))
  if (!(Test-Path $pythonExe)) {
    $tempDir = Join-Path $out "_temp"
    New-Item -ItemType Directory -Force -Path $tempDir | Out-Null
    $tarName = "cpython-$PbsVersion+$PbsTag-x86_64-unknown-linux-gnu-install_only.tar.gz"
    $tarPath = Join-Path $tempDir $tarName
    if (!(Test-Path $tarPath)) {
      $url = "https://github.com/astral-sh/python-build-standalone/releases/download/$PbsTag/cpython-$([uri]::EscapeDataString("$PbsVersion+$PbsTag"))-x86_64-unknown-linux-gnu-install_only.tar.gz"
      Write-Host "Downloading python-build-standalone: $url"
      Invoke-WebRequest -Uri $url -OutFile $tarPath
    }

    Write-Host "Extracting PBS runtime inside Docker: $pythonDir"
    & docker run --rm -v "${repoRoot}:/repo" ubuntu:24.04 bash -c @(
      "mkdir -p /repo/dotnet/src/DeepSeek.OCR2/Bundled/python/$Rid/$effectivePythonVersion",
      "tar -xzf '/repo/dotnet/src/DeepSeek.OCR2/Bundled/_temp/$tarName' -C /repo/dotnet/src/DeepSeek.OCR2/Bundled/python/$Rid/$effectivePythonVersion --strip-components=1",
      "cd /repo/dotnet/src/DeepSeek.OCR2/Bundled/python/$Rid/$effectivePythonVersion",
      "find . -type l -delete",
      "cp bin/$pythonBinName bin/python3",
      "./bin/python3 --version"
    ) -join " && "
    if ($LASTEXITCODE -ne 0) { throw "Docker extraction of the linux runtime failed (exit $LASTEXITCODE)" }
  }

  if (-not $SkipTorch) {
    Write-Host "Downloading linux wheels into: $wheelsDir"
    $indexUrl = if ($TorchPreset -eq "cu118") { "https://download.pytorch.org/whl/cu118" } else { "https://download.pytorch.org/whl/cpu" }
    # torch declares setuptools as a dependency: keep the setuptools wheel in
    # the set -- Python 3.12+ venvs no longer bundle setuptools via ensurepip,
    # so --no-index installs fail without it (3.10's ensurepip still covers it).
    & docker run --rm -v "${repoRoot}:/repo" ubuntu:24.04 $containerPython -m pip download torch==2.6.0 torchvision==0.21.0 torchaudio==2.6.0 -r /repo/dotnet/src/DeepSeek.OCR2/Python/requirements_runtime.txt -d /repo/dotnet/src/DeepSeek.OCR2/Bundled/wheels/$Rid --index-url $indexUrl --extra-index-url https://pypi.org/simple
    if ($LASTEXITCODE -ne 0) { throw "pip download for linux wheels failed (exit $LASTEXITCODE)" }
  }

  if (-not $SkipModel) {
    Write-Host "Downloading model snapshot into: $modelDir (linux runtime)"
    $hfTarget = "/repo/dotnet/src/DeepSeek.OCR2/Bundled/_temp/hf_hub"
    & docker run --rm -v "${repoRoot}:/repo" ubuntu:24.04 bash -c @(
      "rm -rf $hfTarget",
      "$containerPython -m pip install --target $hfTarget huggingface_hub",
      "PYTHONPATH=$hfTarget $containerPython /repo/dotnet/bundle/snapshot_hf_model.py --model $ModelId --out /repo/dotnet/src/DeepSeek.OCR2/Bundled/models/DeepSeek-OCR-2"
    ) -join " && "
    if ($LASTEXITCODE -ne 0) { throw "model snapshot download failed (exit $LASTEXITCODE)" }
  }

  Write-Host "Done. Bundled assets root: $out"
  exit 0
}

$pythonDir = Join-Path $out ("python\\$Rid\\$PythonVersion")
$wheelsDir = Join-Path $out ("wheels\\$Rid")
$modelDir = Join-Path $out ("models\\DeepSeek-OCR-2")

New-Item -ItemType Directory -Force -Path $pythonDir, $wheelsDir, $modelDir | Out-Null

$zipName = "python-$PythonVersion-embed-amd64.zip"
$zipPath = Join-Path $pythonDir $zipName
$pythonExe = Join-Path $pythonDir "python.exe"

if (!(Test-Path $pythonExe)) {
  if (!(Test-Path $zipPath)) {
    $url = "https://www.python.org/ftp/python/$PythonVersion/$zipName"
    Write-Host "Downloading Python embeddable: $url"
    Invoke-WebRequest -Uri $url -OutFile $zipPath
  }
  Write-Host "Extracting Python to: $pythonDir"
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  [IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $pythonDir, $true)
}

$pth = Get-ChildItem -Path $pythonDir -Filter "python*._pth" | Select-Object -First 1
if ($pth) {
  $lines = Get-Content $pth.FullName
  if ($lines -notcontains "Lib\site-packages") { $lines = @("Lib\site-packages") + $lines }
  $lines = $lines | ForEach-Object { if ($_ -eq "#import site") { "import site" } else { $_ } }
  if ($lines -notcontains "import site") { $lines += "import site" }
  Write-Utf8NoBom -Path $pth.FullName -Content ($lines -join "`r`n")
}

$needPip = (-not $SkipTorch) -or (-not $SkipModel)
if ($needPip) {
  Write-Host "Bootstrapping pip for embeddable Python"
  $getPip = Join-Path $pythonDir "get-pip.py"
  if (!(Test-Path $getPip)) {
    Invoke-WebRequest -Uri "https://bootstrap.pypa.io/get-pip.py" -OutFile $getPip
  }

  & $pythonExe $getPip "--disable-pip-version-check" "--no-warn-script-location"
}

if (-not $SkipTorch) {
  Write-Host "Downloading wheels into: $wheelsDir"
  $indexUrl = if ($TorchPreset -eq "cu118") { "https://download.pytorch.org/whl/cu118" } else { "https://download.pytorch.org/whl/cpu" }
  # Single pinned resolution: requirements_runtime's "torch>=1.10" edge must not
  # drift to a newer PyPI release, which co-downloads a second torch wheel.
  # pip running under 3.10 skips torch's setuptools marker (python >= 3.12), so
  # keep a setuptools wheel in the dir for offline installs into user-forced
  # 3.12+ venvs -- Python 3.12+ ensurepip no longer bundles setuptools.
  & $pythonExe -m pip download torch==2.6.0 torchvision==0.21.0 torchaudio==2.6.0 -r (Join-Path $repoRoot "src\\DeepSeek.OCR2\\Python\\requirements_runtime.txt") --dest $wheelsDir --index-url $indexUrl --extra-index-url https://pypi.org/simple
  if ($LASTEXITCODE -ne 0) { throw "pip download for win wheels failed (exit $LASTEXITCODE)" }
}

if (-not $SkipModel) {
  Write-Host "Downloading model snapshot into: $modelDir"
  $hfTarget = Join-Path $out ("_temp\\hf_hub")
  if (Test-Path $hfTarget) { Remove-Item -Recurse -Force $hfTarget }
  New-Item -ItemType Directory -Force -Path $hfTarget | Out-Null

  & $pythonExe -m pip install --upgrade huggingface_hub --target $hfTarget
  if ($LASTEXITCODE -ne 0) { throw "pip install huggingface_hub failed (exit $LASTEXITCODE)" }

  # An embeddable Python with a ._pth file ignores PYTHONPATH, so the temporary
  # target directory has to be exposed through the ._pth file itself.
  $pthFile = Get-ChildItem -Path $pythonDir -Filter "python*._pth" | Select-Object -First 1
  if ($null -eq $pthFile) { throw "No ._pth file found in $pythonDir" }

  $pthLines = @(Get-Content $pthFile.FullName)
  $pthBackup = $pthLines -join "`r`n"
  $relativeHfTarget = "../../../_temp/hf_hub"
  $pthLines = @($pthLines | Where-Object { $_ -ne $relativeHfTarget })
  $pthLines = @($pthLines | Where-Object { $_ -ne "import site" })
  $pthLines += $relativeHfTarget
  $pthLines += "import site"
  Write-Utf8NoBom -Path $pthFile.FullName -Content ($pthLines -join "`r`n")

  try {
    & $pythonExe (Join-Path $PSScriptRoot "snapshot_hf_model.py") --model $ModelId --out $modelDir
    if ($LASTEXITCODE -ne 0) { throw "snapshot_hf_model.py failed (exit $LASTEXITCODE)" }
  }
  finally {
    Write-Utf8NoBom -Path $pthFile.FullName -Content $pthBackup
    Remove-Item -Recurse -Force $hfTarget -ErrorAction SilentlyContinue
  }
}

Write-Host "Done. Bundled assets root: $out"
