$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    New-Item -ItemType Directory -Force -Path work\package\Windows | Out-Null
    & $compiler /nologo /codepage:65001 /target:winexe /out:work\package\Windows\ClipLink.exe /win32icon:work\src\ClipLink.ico /resource:work\package\Mac\hero.png,hero.png /resource:work\src\pixel-frames.png,pixel-frames.png /reference:System.Security.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll work\src\ClipLink.cs
    if ($LASTEXITCODE) { throw 'Windows build failed' }
    & $compiler /nologo /codepage:65001 /out:work\package\Windows\PairTest.exe /reference:work\package\Windows\ClipLink.exe work\PairTest.cs
    if ($LASTEXITCODE) { throw 'Windows test build failed' }
    & .\work\package\Windows\PairTest.exe
    if ($LASTEXITCODE) { throw 'Windows sync test failed' }
    go test work/src/peer.go work/src/peer_test.go
    if ($LASTEXITCODE) { throw 'Peer test failed' }
    $previousPlatform = $env:GOOS, $env:GOARCH, $env:CGO_ENABLED
    try {
        $env:GOOS = 'darwin'
        $env:CGO_ENABLED = '0'
        foreach ($arch in 'arm64','amd64') {
            $env:GOARCH = $arch
            go build -trimpath -ldflags '-s -w' -o "work/package/Mac/peer-$arch" work/src/peer.go
            if ($LASTEXITCODE) { throw "Mac build failed for $arch" }
        }
    } finally {
        $env:GOOS, $env:GOARCH, $env:CGO_ENABLED = $previousPlatform
    }
    python work\package.py
    if ($LASTEXITCODE) { throw 'Packaging failed' }
    python work\mac-direct.py
    if ($LASTEXITCODE) { throw 'Mac packaging failed' }
} finally { Pop-Location }
