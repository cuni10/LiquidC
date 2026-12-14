param(
    [switch]$SkipIosDownload,
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$releaseRoot = Join-Path $repoRoot "release"
$winPortableDir = Join-Path $releaseRoot "windows\portable\LiquidC"
$winPortableZip = Join-Path $releaseRoot "windows\portable\LiquidC-Windows-Portable-x64.zip"
$winInstallerDir = Join-Path $releaseRoot "windows\installer"
$iosReleaseDir = Join-Path $releaseRoot "ios"

New-Item -ItemType Directory -Path (Split-Path $winPortableDir) -Force | Out-Null
New-Item -ItemType Directory -Path $winInstallerDir -Force | Out-Null
New-Item -ItemType Directory -Path $iosReleaseDir -Force | Out-Null

# 1. Publicación portable autocontenida de Windows 11 (x64)
Stop-Process -Name "LiquidC.Windows" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$csproj = Join-Path $repoRoot "windows\LiquidC.Windows\LiquidC.Windows.csproj"
if (Test-Path $winPortableDir) { Remove-Item $winPortableDir -Recurse -Force }

Write-Host "[1/4] Publicando LiquidC.Windows portable (win-x64)..."
& $dotnet publish $csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:Platform=x64 `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true `
    -o $winPortableDir
if ($LASTEXITCODE -ne 0) { throw "Error en dotnet publish." }

# 2. Empaquetado .zip del portable usando .NET nativo
Write-Host "[2/4] Generando archivo ZIP portable..."
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path $winPortableZip) { Remove-Item $winPortableZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $winPortableDir,
    $winPortableZip,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $true
)

# 3. Instalador Windows via Inno Setup
if (-not $SkipInstaller) {
    $iscc = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1

    if ($iscc) {
        Write-Host "[3/4] Compilando instalador con Inno Setup..."
        & $iscc (Join-Path $repoRoot "windows\installer\LiquidC.iss")
        if ($LASTEXITCODE -ne 0) { throw "Error en ISCC.exe." }
    } else {
        Write-Warning "Inno Setup (ISCC.exe) no encontrado; se omitio el instalador."
    }
}

# 4. Descarga del ultimo .ipa exitoso desde GitHub Actions
if (-not $SkipIosDownload) {
    if (Get-Command gh -ErrorAction SilentlyContinue) {
        Write-Host "[4/4] Descargando ultimo LiquidC.ipa exitoso desde GitHub Actions..."
        $runId = & gh run list --repo cuni10/LiquidC --workflow "ios-sidestore-ipa.yml" --status success -L 1 --json databaseId --jq ".[0].databaseId"
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($runId)) {
            $oldIpa = Join-Path $iosReleaseDir "LiquidC.ipa"
            if (Test-Path $oldIpa) { Remove-Item $oldIpa -Force }
            & gh run download $runId.Trim() --repo cuni10/LiquidC --name "LiquidC-iOS26-SideStore-IPA" --dir $iosReleaseDir
            if ($LASTEXITCODE -ne 0) { Write-Warning "No se pudo descargar el artifact de iOS (run $runId)." }
        } else {
            Write-Warning "No se encontro ningun run exitoso de ios-sidestore-ipa.yml."
        }
    } else {
        Write-Warning "GitHub CLI (gh) no esta instalado; se omitio la descarga del .ipa."
    }
}

Write-Host "`nOutputs listos en: $releaseRoot"
