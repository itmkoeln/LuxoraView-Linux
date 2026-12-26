<#
.SYNOPSIS
    Dies ist die Linux-Version von LuxoraView (Avalonia / .NET 10).
    Veröffentlicht LuxoraView für Linux und den freedesktop-Thumbnailer von Windows aus und erstellt das FHS-Staging-Verzeichnis.
    Der automatische Paketbau für Debian, Ubuntu, openSUSE, Fedora, Rocky Linux, Arch Linux, Manjaro, Flatpak und Snap erfolgt unter Linux oder in GitHub Actions.
.EXAMPLE
    .\packaging\build.ps1 -Arch x64
    .\packaging\build.ps1 -Arch all -NoRestore
    .\packaging\build.ps1 -Arch x64 -Version 1.21.0 -PushTag
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64', 'all')]
    [string]$Arch = 'x64',
    [string]$Version = '',
    [switch]$ReadyToRun,
    [switch]$NoRestore,
    [switch]$PushTag
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$RootDir     = Split-Path -Parent $PSScriptRoot
$AppCsproj   = Join-Path $RootDir 'src\LuxoraView.Linux\LuxoraView.Linux.csproj'
$ThumbCsproj = Join-Path $RootDir 'src\LuxoraView.Thumbnailer\LuxoraView.Thumbnailer.csproj'
$CommonDir   = Join-Path $RootDir 'packaging\common'
$OutDir      = Join-Path $RootDir 'packaging\out'

if ([string]::IsNullOrWhiteSpace($Version)) {
    $m = [regex]::Match((Get-Content $AppCsproj -Raw), '<Version>([^<]+)</Version>')
    $Version = if ($m.Success) { $m.Groups[1].Value.Trim() } else { '1.20.0' }
}

function Build-Arch([string]$TargetArch) {
    $rid       = "linux-$TargetArch"
    $stageDir  = Join-Path $OutDir "stage-$TargetArch"
    $appDir    = Join-Path $stageDir 'usr\lib\luxoraview'
    $binDir    = Join-Path $stageDir 'usr\bin'
    $thumbTmp  = Join-Path $OutDir "tmp-thumb-$TargetArch"

    Write-Host "=== Baue LuxoraView $Version für $rid ===" -ForegroundColor Cyan

    if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
    if (Test-Path $thumbTmp) { Remove-Item -Recurse -Force $thumbTmp }

    $dirs = @(
        $appDir,
        $binDir,
        (Join-Path $stageDir 'usr\share\applications'),
        (Join-Path $stageDir 'usr\share\metainfo'),
        (Join-Path $stageDir 'usr\share\icons\hicolor\scalable\apps'),
        (Join-Path $stageDir 'usr\share\icons\hicolor\64x64\apps'),
        (Join-Path $stageDir 'usr\share\icons\hicolor\512x512\apps'),
        (Join-Path $stageDir 'usr\share\thumbnailers'),
        (Join-Path $stageDir 'usr\share\mime\packages'),
        (Join-Path $stageDir 'usr\share\licenses\luxoraview\LibRaw')
    )
    foreach ($d in $dirs) { New-Item -ItemType Directory -Force -Path $d | Out-Null }

    $r2rVal = if ($ReadyToRun) { 'true' } else { 'false' }
    $baseArgs = @(
        'publish',
        '-c', 'Release',
        '-r', $rid,
        '--self-contained', 'true',
        '-p:PublishSingleFile=false',
        '-p:PublishTrimmed=false',
        "-p:PublishReadyToRun=$r2rVal",
        '-p:DebugType=none',
        '-p:DebugSymbols=false',
        "-p:Version=$Version"
    )
    if ($NoRestore) { $baseArgs += '--no-restore' }

    Write-Host "  -> dotnet publish LuxoraView.Linux ($rid) ..."
    & dotnet @baseArgs $AppCsproj -o $appDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish LuxoraView.Linux fehlgeschlagen (Exit $LASTEXITCODE)" }

    Write-Host "  -> dotnet publish LuxoraView.Thumbnailer ($rid) ..."
    & dotnet @baseArgs $ThumbCsproj -o $thumbTmp
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish LuxoraView.Thumbnailer fehlgeschlagen (Exit $LASTEXITCODE)" }

    # Fehlende Dateien + Thumbnailer-Artefakte in usr/lib/luxoraview übernehmen
    Get-ChildItem -Path $thumbTmp | ForEach-Object {
        $dest = Join-Path $appDir $_.Name
        if ($_.Name -like 'luxoraview-thumbnailer*' -or -not (Test-Path $dest)) {
            Copy-Item -Path $_.FullName -Destination $dest -Recurse -Force
        }
    }
    Remove-Item -Recurse -Force $thumbTmp

    # POSIX-Wrapper in usr/bin (Windows erzeugt keine relativen Linux-Symlinks ohne Entwicklermodus)
    $lf = "`n"
    [System.IO.File]::WriteAllText((Join-Path $binDir 'luxoraview'), "#!/bin/sh${lf}exec /usr/lib/luxoraview/luxoraview `"`$@`"${lf}")
    [System.IO.File]::WriteAllText((Join-Path $binDir 'luxoraview-thumbnailer'), "#!/bin/sh${lf}exec /usr/lib/luxoraview/luxoraview-thumbnailer `"`$@`"${lf}")

    # Desktop-Integration
    Copy-Item (Join-Path $CommonDir 'io.luxoraview.LuxoraView.desktop')      (Join-Path $stageDir 'usr\share\applications\') -Force
    Copy-Item (Join-Path $CommonDir 'io.luxoraview.LuxoraView.metainfo.xml') (Join-Path $stageDir 'usr\share\metainfo\') -Force
    Copy-Item (Join-Path $CommonDir 'luxoraview.thumbnailer')                (Join-Path $stageDir 'usr\share\thumbnailers\') -Force
    Copy-Item (Join-Path $CommonDir 'io.luxoraview.LuxoraView.xml')          (Join-Path $stageDir 'usr\share\mime\packages\') -Force

    # Icons (vorhandene SVG + 64/512 PNG; alle Zwischenstufen erzeugt build.sh unter Linux mit rsvg-convert/magick)
    Copy-Item (Join-Path $CommonDir 'icons\hicolor\scalable\apps\io.luxoraview.LuxoraView.svg') (Join-Path $stageDir 'usr\share\icons\hicolor\scalable\apps\') -Force
    Copy-Item (Join-Path $CommonDir 'icons\hicolor\64x64\apps\io.luxoraview.LuxoraView.png')    (Join-Path $stageDir 'usr\share\icons\hicolor\64x64\apps\') -Force
    Copy-Item (Join-Path $CommonDir 'icons\hicolor\512x512\apps\io.luxoraview.LuxoraView.png')  (Join-Path $stageDir 'usr\share\icons\hicolor\512x512\apps\') -Force

    # Lizenzen
    if (Test-Path (Join-Path $RootDir 'LICENSE')) { Copy-Item (Join-Path $RootDir 'LICENSE') (Join-Path $stageDir 'usr\share\licenses\luxoraview\LICENSE') -Force }
    Copy-Item (Join-Path $RootDir 'installer\license\*.txt')     (Join-Path $stageDir 'usr\share\licenses\luxoraview\') -Force
    Copy-Item (Join-Path $RootDir 'third_party\LibRaw\*')        (Join-Path $stageDir 'usr\share\licenses\luxoraview\LibRaw\') -Force

    Write-Host "  -> Staging fertig: $stageDir" -ForegroundColor Green
    Write-Host "  -> Hinweis: Für .deb/.rpm/.pkg.tar.zst, Flatpak und Snap bitte unter Linux (oder WSL/CI) bauen." -ForegroundColor Yellow
}

$targets = if ($Arch -eq 'all') { @('x64', 'arm64') } else { @($Arch) }
foreach ($t in $targets) { Build-Arch $t }

if ($PushTag) {
    $git = (Get-Command git -ErrorAction SilentlyContinue)?.Source
    if (-not $git -and (Test-Path 'C:\Program Files\Git\cmd\git.exe')) { $git = 'C:\Program Files\Git\cmd\git.exe' }
    if (-not $git) { throw 'git wurde nicht gefunden.' }

    $tag = "v$Version"
    Write-Host "=== Aktualisiere Version auf $Version, erstelle Tag $tag und pushe ===" -ForegroundColor Cyan

    # Version in csproj, snapcraft.yaml und PKGBUILD synchronisieren
    $csprojContent = Get-Content $AppCsproj -Raw
    $newCsproj = [regex]::Replace($csprojContent, '<Version>[^<]+</Version>', "<Version>$Version</Version>")
    if ($newCsproj -ne $csprojContent) { Set-Content $AppCsproj $newCsproj -NoNewline -Encoding utf8 }

    $snapFile = Join-Path $RootDir 'packaging\snap\snapcraft.yaml'
    if (Test-Path $snapFile) {
        $snapContent = Get-Content $snapFile -Raw
        $newSnap = [regex]::Replace($snapContent, "(?m)^version:\s*'[^']+'", "version: '$Version'")
        if ($newSnap -ne $snapContent) { Set-Content $snapFile $newSnap -NoNewline -Encoding utf8 }
    }

    foreach ($pkg in @('packaging\arch\PKGBUILD', 'packaging\arch\PKGBUILD-bin')) {
        $f = Join-Path $RootDir $pkg
        if (Test-Path $f) {
            $c = Get-Content $f -Raw
            $nc = [regex]::Replace($c, '(?m)^pkgver=.*$', "pkgver=$Version")
            if ($nc -ne $c) { Set-Content $f $nc -NoNewline -Encoding utf8 }
        }
    }

    Push-Location $RootDir
    try {
        $status = & $git status --porcelain
        if ($status) {
            & $git add -A
            & $git commit -m "Release $tag"
            if ($LASTEXITCODE -ne 0) { throw "git commit fehlgeschlagen" }
        }
        $tagExists = & $git tag -l $tag
        if (-not $tagExists) {
            & $git tag -a $tag -m "LuxoraView $Version for Linux"
            if ($LASTEXITCODE -ne 0) { throw "git tag fehlgeschlagen" }
        } else {
            Write-Host "  -> Tag $tag existiert bereits lokal." -ForegroundColor Yellow
        }
        & $git push origin HEAD $tag
        if ($LASTEXITCODE -ne 0) { throw "git push fehlgeschlagen" }
        Write-Host "  -> Branch und Tag $tag erfolgreich zu origin gepusht!" -ForegroundColor Green
    }
    finally { Pop-Location }
}
