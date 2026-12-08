param(
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csprojPath = Join-Path $root "src\KisiselAjanda\KisiselAjanda.csproj"
$publishDir = Join-Path $root "publish\win-x64"
$issPath = Join-Path $root "installer\KisiselAjanda.iss"
$releaseDir = Join-Path $root "release"

# Read or update <Version> in .csproj
[xml]$csproj = Get-Content $csprojPath -Encoding UTF8
$verNode = $csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = $verNode.Version.Trim()
} else {
    $Version = $Version.Trim().TrimStart('v', 'V')
    $verNode.Version = $Version
    $csproj.Save($csprojPath)
    Write-Host "Proje surumu guncellendi: v$Version" -ForegroundColor Cyan
}

Write-Host ""
Write-Host "=== 1/2: Tam Bagimsiz (Self-Contained win-x64) Derleniyor (v$Version) ===" -ForegroundColor Yellow
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

dotnet publish $csprojPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:Version=$Version `
    -o $publishDir

if ($LASTEXITCODE -ne 0) { throw "dotnet publish basarisiz oldu!" }

Write-Host ""
Write-Host "=== 2/2: Inno Setup ile KisiselAjanda-Setup-$Version.exe Olusturuluyor ===" -ForegroundColor Yellow
$isccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) bulunamadi. Kurmak icin: winget install JRSoftware.InnoSetup"
}

& $iscc "/DMyAppVersion=$Version" $issPath
if ($LASTEXITCODE -ne 0) { throw "Inno Setup derlemesi basarisiz oldu!" }

$outputExe = Join-Path $releaseDir "KisiselAjanda-Setup-$Version.exe"
$sizeMb = [Math]::Round((Get-Item $outputExe).Length / 1MB, 1)
Write-Host ""
Write-Host "[OK] BASARILI! Kurulum dosyasi hazir:" -ForegroundColor Green
Write-Host "  $outputExe ($sizeMb MB)" -ForegroundColor White
Write-Host "GitHub Releases: https://github.com/ogzhnylcn/KisiselAjanda/releases/new" -ForegroundColor Cyan
Write-Host "  Tag: v$Version  |  Dosya: KisiselAjanda-Setup-$Version.exe" -ForegroundColor Cyan
