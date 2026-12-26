param(
    [Parameter(Mandatory = $true)][string]$MakeAppx,
    [switch]$DesktopChecks,
    [switch]$OnlineCheck
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$manifest = [xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AppxManifest.xml'))
$version = [version]$manifest.Package.Identity.Version
$label = if ($version.Revision -eq 0) { $version.ToString(3) } else { $version.ToString() }
$dist = Join-Path $project 'dist'
$stage = Join-Path $dist ('stage-' + [Guid]::NewGuid().ToString('N'))
$app = Join-Path $stage 'app'
$bundle = Join-Path $stage 'bundle'
$package = Join-Path $bundle 'StillLyrics.WeChatEdition.msix'
$output = Join-Path $dist ("StillLyrics-" + $label + "-Windows-x64.zip")
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Get-ReleaseDigest([string]$FilePath) {
    $stream = [IO.File]::OpenRead($FilePath)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
    finally { $stream.Dispose(); $sha.Dispose() }
}
try {
    [void][IO.Directory]::CreateDirectory((Join-Path $bundle 'packaging'))
    [void][IO.Directory]::CreateDirectory((Join-Path $bundle 'WeChatEdition'))
    & (Join-Path $project 'build.ps1') -OutputDirectory $app -WeChatEdition -MakeAppx $MakeAppx -PackagePath $package -Check -WindowCheck:$DesktopChecks -FrameCheck:$DesktopChecks -FrostCheck:$DesktopChecks -OnlineCheck:$OnlineCheck
    $exe = Join-Path $app 'StillLyrics.exe'
    if ([Reflection.AssemblyName]::GetAssemblyName($exe).Version -ne $version) { throw 'Executable version mismatch.' }
    Copy-Item -LiteralPath $exe -Destination $bundle
    Copy-Item -LiteralPath (Join-Path $app 'AppxManifest.xml') -Destination (Join-Path $bundle 'WeChatEdition')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'StartRegistered.ps1') -Destination (Join-Path $bundle 'packaging')
    foreach ($file in @('README.md','LICENSE')) { Copy-Item -LiteralPath (Join-Path $project $file) -Destination $bundle }
    $launcher = Join-Path $project 'LaunchStillLyrics.cmd'
    Copy-Item -LiteralPath $launcher -Destination $bundle
    $zip = Join-Path $stage 'release.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle, $zip)
    $check = Join-Path $stage 'verify'
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, $check)
    if ((Get-ReleaseDigest $launcher) -ne (Get-ReleaseDigest (Join-Path $check 'LaunchStillLyrics.cmd'))) { throw 'Launcher mismatch.' }
    $unpacked = Join-Path $stage 'msix'
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $check 'StillLyrics.WeChatEdition.msix'), $unpacked)
    foreach ($file in @('StillLyrics.exe','AppxManifest.xml')) {
        $expected = Get-ReleaseDigest (Join-Path $app $file)
        if ((Get-ReleaseDigest (Join-Path $unpacked $file)) -ne $expected) { throw "MSIX mismatch: $file" }
    }
    if ((Get-ReleaseDigest $exe) -ne (Get-ReleaseDigest (Join-Path $check 'StillLyrics.exe'))) { throw 'Portable executable mismatch.' }
    if (Test-Path -LiteralPath $output) { [IO.File]::Replace($zip, $output, (Join-Path $stage 'previous.zip')) }
    else { [IO.File]::Move($zip, $output) }
    Write-Output $output
    Write-Output (Get-ReleaseDigest $output)
} finally {
    if (Test-Path -LiteralPath $stage) {
        $resolved = (Resolve-Path -LiteralPath $stage).Path
        if ((Split-Path $resolved -Parent) -eq (Resolve-Path -LiteralPath $dist).Path -and
            (Split-Path $resolved -Leaf) -match '^stage-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
