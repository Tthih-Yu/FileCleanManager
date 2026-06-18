param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Src = Join-Path $Root "src"
$Dist = Join-Path $Root "dist"
$Icon = Join-Path $Root "assets\CleanWin.ico"
$Csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Wpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"

if (-not (Test-Path $Csc)) {
    throw "Cannot find csc.exe at $Csc"
}

New-Item -ItemType Directory -Force -Path $Dist | Out-Null

$sources = @(
    "Models.cs",
    "Formatters.cs",
    "CleanupRules.cs",
    "FileSystemScanner.cs",
    "ModernApp.cs"
) | ForEach-Object { Join-Path $Src $_ }
$out = Join-Path $Dist "CleanWin.exe"
$iconArgs = @()
if (Test-Path $Icon) {
    $iconArgs += "/win32icon:$Icon"
}

& $Csc `
    /nologo `
    /codepage:65001 `
    /target:winexe `
    /main:CleanWin.ModernProgram `
    /platform:x64 `
    /optimize+ `
    /warn:4 `
    /out:$out `
    $iconArgs `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:Microsoft.VisualBasic.dll `
    /reference:System.Xaml.dll `
    /reference:System.Windows.Forms.dll `
    /reference:"$Wpf\WindowsBase.dll" `
    /reference:"$Wpf\PresentationCore.dll" `
    /reference:"$Wpf\PresentationFramework.dll" `
    $sources

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

Write-Host "Built $out"
