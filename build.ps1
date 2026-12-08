$ErrorActionPreference = "Stop"
$projRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$distDir = Join-Path $projRoot "dist"
if (-not (Test-Path $distDir)) { New-Item -ItemType Directory -Path $distDir | Out-Null }

$outExe = Join-Path $distDir "vivo-Office-Kit-English-Setup-by-X-APPs.exe"
$srcCs = Join-Path $projRoot "src\Program.cs"
$manifest = Join-Path $projRoot "src\app.manifest"
$ico = Join-Path $projRoot "assets\xapps.ico"
$logo = Join-Path $projRoot "assets\xapps-logo.png"
$pack = Join-Path $projRoot "src\Resources\xapps_patchpack.gz"

Write-Host "Compiling vivo-Office-Kit-English-Setup-by-X-APPs.exe ..." -ForegroundColor Cyan
& $csc `
    /nologo `
    /optimize+ `
    /target:winexe `
    /platform:x64 `
    "/out:$outExe" `
    "/win32icon:$ico" `
    "/win32manifest:$manifest" `
    "/resource:$logo,xapps-logo.png" `
    "/resource:$pack,xapps_patchpack.gz" `
    /r:System.dll `
    /r:System.Core.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    $srcCs

if ($LASTEXITCODE -ne 0) {
    throw "csc.exe compilation failed with exit code $LASTEXITCODE"
}

$sz = [math]::Round(((Get-Item $outExe).Length / 1MB), 2)
Write-Host "SUCCESS! Built $outExe ($sz MB)" -ForegroundColor Green
