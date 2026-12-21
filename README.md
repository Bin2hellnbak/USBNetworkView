# USBNetworkView

USBNetworkView is a small WinUI 3 app for Windows 11 x64. It shows how USB devices connect to your PC and which devices share a hub. Plugging in or removing a device updates the map automatically.

## Install on Windows 11 x64

**[Download USBNetworkView Setup](https://github.com/Bin2hellnbak/USBNetworkView/releases/download/v1.1.0/USBNetworkView-1.1.0-Setup.exe)**

Open the downloaded file and click **Install**. USBNetworkView opens automatically. Next time, find it in **Start**. Setup includes the required runtimes and installs for your Windows account. You can uninstall it from **Settings → Apps → Installed apps**.

The installer is unsigned, so Windows may show a publisher warning. The optional **Start traffic** feature may request administrator approval.

### Other download options

- **[Portable ZIP](https://github.com/Bin2hellnbak/USBNetworkView/releases/download/v1.1.0/USBNetworkView-1.1.0-win-x64-portable.zip)** — Extract everything to a writable folder and open **USBNetworkView.exe**. Keep the files together.
- **Already on v1.1.0 or later?** Keep using your current copy. Both editions support the same small updates.
- **[One-time patch for v1.0.0](https://github.com/Bin2hellnbak/USBNetworkView/releases/download/v1.1.0/USBNetworkView-1.1.0-win-x64-core1-update.zip)** — Close the app, extract the patch beside the existing USBNetworkView.exe, replace USBNetworkView.dll and reopen the app. This patch requires an existing copy.

### How updates work

- Starting with 1.1.0, the app checks this repository’s latest stable GitHub release at startup and every six hours. Open **Updates** to check manually, pause automatic updates or restart when ready. Checks contact GitHub and send no USB device information.
- Compatible updates replace one file, USBNetworkView.dll. Each patch contains the latest app code so you can skip versions. The runtime and all other files stay in place. Monitoring sessions running as administrator skip automatic updates. Open the app normally to update.
- The updater trusts this GitHub repository over HTTPS. It checks the SHA-256 digest from GitHub’s release metadata, the archive contents and the assembly name and version. This integrity check is not an independent publisher signature. The previous file is kept as USBNetworkView.dll.previous. To roll back, close the app, create an empty .disable-auto-update file in the folder, and restore the previous file as USBNetworkView.dll.
- If a release needs a different runtime or additional files, the app directs you to GitHub for a fresh portable download. It never automatically downloads the full ZIP.


## Explore your USB connections

- **Tree** shows the PC, root hubs, downstream hubs and devices. Click a hub to collapse or expand its branch. Click a device to see its hardware identifiers.
- **List** shows the same connections in a compact layout with port numbers.
- **Navigation** lets you drag the background to pan and use the mouse wheel to zoom around the pointer. Click the percentage for actual size or **Fit** to see the whole tree.
- **Speed guide** explains the amber highlights and shows potential bottlenecks.

## Read the speeds

The PC and root hub labels show the fastest confirmed port capability. For example, **5+ Gbps** means Windows confirms at least 5 Gbps. Individual ports may have different limits.

A downstream hub shows its negotiated link to its parent. If a hub reads **480 Mbps shared**, all devices on that branch share that upstream link. Amber indicates a step down in speed or a device operating below its reported capability. A slower link can be normal for the hardware.

## Monitor live traffic

Click **Start traffic** and approve the Windows administrator prompt if requested. The map and link speeds work without elevation.

USBNetworkView uses Windows USB Controller Extension (UCX) event tracing to count completed transfer bytes in memory. It requests transfer headers and topology information and does not save USB payloads or trace files. Click **Stop traffic** or close the app to end the session.

- Readings update once a second with a short delay. Totals include both directions and all devices below a hub, even when collapsed.
- **Unavailable** means the app could not map a reading. **≥** marks a partial total. Coverage depends on the USB controller and its driver.
- Red indicates combined traffic at or above 75% of the nominal link rate. This is a guide to heavy use. Protocol overhead, bandwidth reservations and full-duplex transfers affect actual capacity, so a percentage alone cannot establish congestion.

## Build and run

Use Windows 11 x64 with the .NET 10 SDK and Windows App Runtime compatible with the Windows App SDK 2.7.2 package referenced by the project. The build restores WinUI and Windows SDK build tools from NuGet.

```powershell
git clone https://github.com/Bin2hellnbak/USBNetworkView.git
Set-Location USBNetworkView
dotnet build -c Release
.\bin\Release\net10.0-windows10.0.26100.0\win-x64\USBNetworkView.exe
```

The default build is unpackaged and framework-dependent. To use it on another PC, copy the entire output folder and install the matching x64 .NET 10 and Windows App runtimes.

## Publishing small updates

Use this process only for code changes that work with the existing portable runtime. A patch contains the complete USBNetworkView.dll and can take users straight from any compatible version to the latest one.

1. Increase the three-part Version in USBNetworkView.csproj. Test on a copy of the portable app. Leave the original runtime and the Windows SDK reference unchanged.
2. Push a commit to main with the exact message `Release USBNetworkView v1.1.1`, substituting the new version. The version must match the project. Use `Release USBNetworkView v1.1.1 [dry run]` to test the build without publishing. After a dry run, a new commit with the exact release message can publish the same source.
3. Check [Portable update](https://github.com/Bin2hellnbak/USBNetworkView/actions/workflows/portable-update.yml). The Windows job validates the project against the supported runtime and checks the patch contents. Only the release job can publish. It rejects older or duplicate versions and uploads just the patch to GitHub Releases.

Normal commits do not publish anything. Never use the patch workflow to ship runtime, native library, icon or external asset changes. Those need a separately tested full portable build and a new compatibility identifier.

### Manual fallback

From the repository root in PowerShell 7 with the .NET 10 SDK, run `./Build-Update.ps1`. It cleans up its temporary build and leaves a verified ZIP in `bin/updates`. Test the patch, then attach only the matching `USBNetworkView-<version>-win-x64-core1-update.zip` to a [new stable release](https://github.com/Bin2hellnbak/USBNetworkView/releases/new) tagged `v<version>` at the tested commit. Keep the generated filename, make the release latest and link new users to the full portable ZIP above.
