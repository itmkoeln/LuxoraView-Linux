# Baut LuxoraView + Miniatur-Provider und erzeugt installer\Output\LuxoraView-Setup-<Version>.exe
# Voraussetzungen: .NET 10 SDK, Inno Setup 6.5+ (wird bei Bedarf per winget installiert)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

Remove-Item -Recurse -Force "$root\publish" -ErrorAction SilentlyContinue
dotnet publish "$root\src\LuxoraView\LuxoraView.csproj" -c Release -r win-x64 --self-contained false -o "$root\publish"
if ($LASTEXITCODE -ne 0) { throw "Publish LuxoraView fehlgeschlagen" }
dotnet publish "$root\src\LuxoraView.Thumbs\LuxoraView.Thumbs.csproj" -c Release -r win-x64 --self-contained false -o "$root\publish"
if ($LASTEXITCODE -ne 0) { throw "Publish LuxoraView.Thumbs fehlgeschlagen" }

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    winget install --id JRSoftware.InnoSetup -e --accept-package-agreements --accept-source-agreements
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) { throw "Inno Setup (ISCC.exe) nicht gefunden – bitte von https://jrsoftware.org/isdl.php installieren." }

& $iscc "$root\installer\LuxoraView.iss"
if ($LASTEXITCODE -ne 0) { throw "Inno-Compiler meldete Fehler" }
Write-Host "Fertig: $root\installer\Output"
