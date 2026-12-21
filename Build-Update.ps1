# Run from PowerShell 7 on Windows with the .NET 10 SDK.
# Produces one small cumulative update. It never uploads or installs anything.
[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin/updates'))
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'USBNetworkView.csproj'
$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part project version.' }
$publish = Join-Path $PSScriptRoot 'bin/UpdateBuild'
dotnet publish $project -c Release -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -p:DebugType=None -o $publish
if ($LASTEXITCODE) { throw 'Publish failed.' }
# Both public portable baselines use WinRT.Runtime 2.3.1. An SDK change can
# silently produce a patch referencing assemblies absent on older machines.
$winrt = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $publish 'WinRT.Runtime.dll'))
if ($winrt.Version.ToString() -ne '2.3.1.0') {
    throw 'Incompatible WinRT runtime. Do not distribute this build as a core1 update.'
}
$dll = Join-Path $publish 'USBNetworkView.dll'
$identity = [Reflection.AssemblyName]::GetAssemblyName($dll)
if ($identity.Name -ne 'USBNetworkView' -or $identity.Version.ToString() -ne "$version.0") {
    throw 'Unexpected assembly identity.'
}
New-Item -Path $OutputDirectory -ItemType Directory -Force | Out-Null
$archive = Join-Path $OutputDirectory "USBNetworkView-$version-win-x64-core1-update.zip"
Compress-Archive -LiteralPath $dll -DestinationPath $archive -CompressionLevel Optimal -Force
Get-Item $archive | Select-Object Name,Length
Get-FileHash $archive -Algorithm SHA256
