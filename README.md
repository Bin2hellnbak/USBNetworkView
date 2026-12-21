# USBNetworkView

USBNetworkView is a small WinUI 3 app for Windows 11 x64. It shows how USB devices connect to your PC and which devices share a hub. Plugging in or removing a device updates the map automatically.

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
