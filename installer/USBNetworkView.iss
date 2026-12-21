; Compile with Inno Setup 6 from this folder. Extract the v1.1.0 portable
; archive to ..\bin\installer-input first. No runtime downloads at setup time.
[Setup]
AppId=Bin2hellnbak.USBNetworkView
AppName=USBNetworkView
AppVersion=1.1.0
AppPublisher=Bin2hellnbak
AppPublisherURL=https://github.com/Bin2hellnbak/USBNetworkView
AppUpdatesURL=https://github.com/Bin2hellnbak/USBNetworkView/releases
DefaultDirName={localappdata}\Programs\USBNetworkView
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
DisableFinishedPage=yes
OutputDir=..\bin\installer-output
OutputBaseFilename=USBNetworkView-1.1.0-Setup
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\usb.ico
UninstallDisplayIcon={app}\USBNetworkView.exe
VersionInfoVersion=1.1.0.0

[Files]
Source: "..\bin\installer-input\*"; DestDir: "{app}"; Excludes: "START HERE.txt"; Flags: recursesubdirs

[Icons]
Name: "{userprograms}\USBNetworkView"; Filename: "{app}\USBNetworkView.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\USBNetworkView.exe"; WorkingDir: "{app}"; Flags: nowait skipifsilent

[UninstallDelete]
Type: files; Name: "{app}\USBNetworkView.dll.previous"
Type: files; Name: "{app}\.disable-auto-update"
