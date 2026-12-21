# PowerShell 7, .NET 10 SDK, Windows x64. Only the small patch is retained.
[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin/updates'))
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'USBNetworkView.csproj'
$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part project version.' }

$root = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$leaf = '.patch-build-' + [guid]::NewGuid().ToString('N')
$build = Join-Path $root "bin/$leaf"
$publish = Join-Path $build 'app'
New-Item -ItemType Directory -Path $build | Out-Null
try {
    dotnet publish $project -c Release -r win-x64 --self-contained true --artifacts-path "$build/artifacts" -p:WindowsAppSDKSelfContained=true -p:DebugType=None -o $publish
    if ($LASTEXITCODE) { throw 'Publish failed.' }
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
    $name = "USBNetworkView-$version-win-x64-core1-update.zip"
    $archive = Join-Path $build $name
    Compress-Archive -LiteralPath $dll -DestinationPath $archive -CompressionLevel Optimal
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        if ($zip.Entries.Count -ne 1 -or $zip.Entries[0].FullName -cne 'USBNetworkView.dll' -or
            $zip.Entries[0].Length -gt 16MB -or (Get-Item $archive).Length -gt 8MB) {
            throw 'Archive does not meet the portable updater requirements.'
        }
        $stream = $zip.Entries[0].Open()
        try { $digest = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
        if ($digest -ne (Get-FileHash $dll).Hash) { throw 'Archive verification failed.' }
    } finally { $zip.Dispose() }
    $destination = Join-Path $OutputDirectory $name
    Copy-Item -LiteralPath $archive -Destination $destination -Force
    Get-Item $destination | Select-Object Name,Length
    Get-FileHash $destination -Algorithm SHA256
} finally {
    $resolved = (Resolve-Path -LiteralPath $build).Path
    if ($resolved -ne "$root\bin\$leaf" -or (Get-Item -Force -LiteralPath $build).LinkType -or
        (Get-Item -LiteralPath "$root\bin").LinkType) { throw 'Unexpected temporary folder.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
