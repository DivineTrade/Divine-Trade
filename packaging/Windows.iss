#define BuildDir GetEnv("RUNNER_TEMP") + "\DivineTrade-publish"
#define AppVersionString GetFileVersion(BuildDir + "\DivineTrade.exe")
[Setup]
AppId=DivineTrade.PoE2
AppName=DivineTrade
AppVersion={#AppVersionString}
AppPublisher=DivineTrade
AppPublisherURL=https://github.com/DivineTrade/Divine-Trade
DefaultDirName={localappdata}\Programs\DivineTrade
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
DisableDirPage=yes
UninstallDisplayIcon={app}\DivineTrade.exe
SetupIconFile=..\Assets\DivineTrade.ico
OutputBaseFilename=DivineTrade-Setup-x64
Compression=lzma2/fast
SolidCompression=yes
AppMutex=Local\DivineTrade.ItemInspector

[Files]
Source: "{#BuildDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\DivineTrade"; Filename: "{app}\DivineTrade.exe"

[Run]
Filename: "{app}\DivineTrade.exe"; Description: "Start DivineTrade"; Flags: nowait postinstall skipifsilent
