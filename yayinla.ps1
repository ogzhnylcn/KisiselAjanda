param(
    [Parameter(Mandatory=$true)]
    [string]$Version,
    [string]$Mesaj = "Yeni surum guncellemesi"
)

$ErrorActionPreference = "Stop"
$Version = $Version.Trim().TrimStart('v', 'V')
$tag = "v$Version"
$csprojPath = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "src\KisiselAjanda\KisiselAjanda.csproj"

# Update <Version> in .csproj
[xml]$csproj = Get-Content $csprojPath -Encoding UTF8
$verNode = $csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1
$verNode.Version = $Version
$csproj.Save($csprojPath)

Write-Host "Surum $tag hazirlaniyor ve GitHub'a gonderiliyor..." -ForegroundColor Cyan

git add -A
$status = git status --porcelain
if ($status) {
    git commit -m "$tag - $Mesaj"
}

git push origin main
git tag -f $tag -m "$Mesaj"
git push origin $tag --force

Write-Host ""
Write-Host "[OK] Kodlar ve $tag etiketi GitHub'a gonderildi!" -ForegroundColor Green
Write-Host "GitHub Actions simdi bulutta Setup.exe'yi otomatik derleyip yayinlayacak (2-3 dk)." -ForegroundColor Yellow
Write-Host "Takip linki: https://github.com/ogzhnylcn/KisiselAjanda/actions" -ForegroundColor Cyan
