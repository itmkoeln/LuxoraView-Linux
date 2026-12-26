; LuxoraView – Installer (Inno Setup 6.5+)
; Bauen: build-installer.cmd (oder diese Datei in Inno Setup öffnen und „Compile“ wählen)

#define AppName "LuxoraView"
#define AppVersion "1.20"
#define AppExe "LuxoraView.exe"
#define PublishDir "win-x64"

[Setup]
AppId={{C2E0B8D4-6F1A-4B7E-9D35-7A1E4C8F2B90}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=LuxoraView
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=luxoraview.ico
LicenseFile=license\Lizenz.de.txt
OutputDir=Output
OutputBaseFilename=LuxoraView-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
PrivilegesRequired=admin
ChangesAssociations=yes
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=yes
CloseApplicationsFilter=*.exe
RestartApplications=no

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Types]
Name: "full"; Description: "Vollständig (alle Formate)"
Name: "custom"; Description: "Benutzerdefiniert"; Flags: iscustom

[Components]
Name: "main"; Description: "LuxoraView"; Types: full custom; Flags: fixed
Name: "thumbs"; Description: "Explorer-Miniaturen für PSD, RAW, Affinity und EPS "; Types: full
Name: "ext"; Description: "Dateitypen mit LuxoraView verknüpfen"; Types: full
Name: "ext\std"; Description: "JPG, JPEG, PNG, BMP, TIFF, ICO"; Types: full
Name: "ext\anim"; Description: "Animierte Formate: GIF, APNG, WebP, AVIF, WebM"; Types: full
Name: "ext\modern"; Description: "HEIC, HEIF (auch animiert), JPEG XL"; Types: full
Name: "ext\vec"; Description: "SVG, EPS, PSD"; Types: full
Name: "ext\aff"; Description: "Affinity: AFPHOTO, AFDESIGN, AFPUB, AF, AO"; Types: full
Name: "ext\raw"; Description: "RAW: ORF, RAF, ARW, NEF, CR2, CR3, CRW, DNG, RW2, PEF, X3F, RAW, 3FR, IIQ, KDC, MRW, NRW, RWL, SR2, SRW u. a."; Types: full
Name: "ext\more"; Description: "Weitere Bildformate: TGA, DDS, EXR, HDR, JPEG 2000, PNM, PCX, XCF, QOI, PSB, JPEG XR"; Types: full

[Tasks]
Name: "desktopicon"; Description: "Desktop-Symbol anlegen"; Flags: unchecked
Name: "opendefaults"; Description: "Nach der Installation die Windows-Einstellungen „Standard-Apps“ öffnen (für Formate, die Windows nur mit deiner Bestätigung umstellen lässt)"; Components: ext
Name: "ghostscript"; Description: "Ghostscript installieren (EPS in voller Auflösung; per winget, AGPL-Lizenz)"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,*.xml"; Flags: ignoreversion recursesubdirs createallsubdirs restartreplace uninsrestartdelete; Components: main
Source: "licenses\*"; DestDir: "{app}\licenses\LibRaw"; Flags: ignoreversion; Components: main
Source: "license\*.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion; Components: main

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; 1) .NET 10 Desktop Runtime nachinstallieren, falls nötig (LuxoraView und der Miniatur-Provider brauchen sie)
Filename: "winget.exe"; Parameters: "install --id Microsoft.DotNet.DesktopRuntime.10 -e --accept-package-agreements --accept-source-agreements"; StatusMsg: ".NET 10 Desktop Runtime wird installiert …"; Flags: runhidden waituntilterminated; Check: NeedDotNet
; 2) Miniatur-Provider registrieren (COM) + Handler für die Endungen eintragen
Filename: "{sys}\regsvr32.exe"; Parameters: "/s ""{app}\LuxoraView.Thumbs.comhost.dll"""; StatusMsg: "Explorer-Miniaturen werden registriert …"; Flags: runhidden waituntilterminated; Components: thumbs
Filename: "{app}\{#AppExe}"; Parameters: "--thumbs-handlers"; Flags: runhidden waituntilterminated runasoriginaluser; Components: thumbs
; 3) Dateitypen für den angemeldeten Benutzer registrieren; Endungen ohne bisherige Zuordnung werden direkt übernommen
Filename: "{app}\{#AppExe}"; Parameters: "--register={code:ExtList} --claim-free"; StatusMsg: "Dateitypen werden registriert …"; Flags: runhidden waituntilterminated runasoriginaluser; Components: ext
; 4) Ghostscript
Filename: "winget.exe"; Parameters: "install --id ArtifexSoftware.GhostScript -e --accept-package-agreements --accept-source-agreements"; StatusMsg: "Ghostscript wird installiert …"; Flags: runhidden waituntilterminated; Tasks: ghostscript
; 5) Windows-Standard-Apps öffnen
Filename: "ms-settings:defaultapps"; Flags: shellexec nowait postinstall skipifsilent; Tasks: opendefaults; Description: "Windows-Standard-Apps jetzt öffnen und LuxoraView wählen"
Filename: "{app}\{#AppExe}"; Flags: nowait postinstall skipifsilent; Description: "LuxoraView starten"

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--unregister-all"; Flags: runhidden waituntilterminated; RunOnceId: "UnregExt"
Filename: "{sys}\regsvr32.exe"; Parameters: "/s /u ""{app}\LuxoraView.Thumbs.comhost.dll"""; Flags: runhidden waituntilterminated; RunOnceId: "UnregThumbs"

[Code]
function NeedDotNet: Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := True;
  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Pos('10.', Names[I]) = 1 then begin Result := False; Exit; end;
end;

function ExtList(Param: String): String;
begin
  Result := '';
  if WizardIsComponentSelected('ext\std')    then Result := Result + 'jpg,jpeg,jpe,jfif,png,bmp,tif,tiff,ico,';
  if WizardIsComponentSelected('ext\anim')   then Result := Result + 'gif,apng,webp,avif,webm,';
  if WizardIsComponentSelected('ext\modern') then Result := Result + 'heic,heif,hif,heics,heifs,jxl,';
  if WizardIsComponentSelected('ext\vec')    then Result := Result + 'svg,eps,psd,';
  if WizardIsComponentSelected('ext\aff')    then Result := Result + 'afphoto,afdesign,afpub,af,ao,';
  if WizardIsComponentSelected('ext\raw')    then Result := Result + 'orf,raf,arw,nef,cr2,cr3,crw,dng,rw2,pef,x3f,raw,3fr,ari,dcr,drf,erf,gpr,iiq,k25,kdc,mdc,mef,mrw,nrw,pxn,rwl,sr2,srf,srw,';
  if WizardIsComponentSelected('ext\more')   then Result := Result + 'tga,dds,exr,hdr,jp2,j2k,j2c,jpc,pbm,pgm,ppm,pnm,pam,pcx,dcx,sgi,xcf,qoi,psb,dib,jxr,wdp,hdp,';
  if (Result <> '') and (Result[Length(Result)] = ',') then Delete(Result, Length(Result), 1);
end;
