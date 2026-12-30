# Builds dist\WallpaperGlass.exe with the C# compiler that ships with Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
& $csc /nologo /codepage:65001 /target:winexe /optimize+ "/win32icon:$PSScriptRoot\src\icon.ico" "/out:$out\WallpaperGlass.exe" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll "$PSScriptRoot\src\WallpaperGlass.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Get-Item "$out\WallpaperGlass.exe"
