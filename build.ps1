$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    New-Item -ItemType Directory -Force -Path work\package\Windows | Out-Null
    & $compiler /nologo /codepage:65001 /target:winexe /out:work\package\Windows\ClipLink.exe /win32icon:work\src\ClipLink.ico /resource:work\package\Mac\hero.png,hero.png /resource:work\src\pixel-frames.png,pixel-frames.png /reference:System.Security.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll work\src\ClipLink.cs
    if ($LASTEXITCODE) { throw 'Windows build failed' }
    python work\package.py
    if ($LASTEXITCODE) { throw 'Packaging failed' }
    python work\mac-direct.py
    if ($LASTEXITCODE) { throw 'Mac packaging failed' }
} finally { Pop-Location }
