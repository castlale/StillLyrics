param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'bin'), [switch]$Check, [switch]$WindowCheck, [switch]$OnlineCheck, [switch]$WeChatEdition, [switch]$FrostCheck, [string]$MakeAppx, [switch]$FrameCheck,
    [switch]$CompactPreview, [string]$PackagePath = (Join-Path $PSScriptRoot 'StillLyrics.WeChatEdition.msix'), [string]$WebView2Package)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$outDir = $OutputDirectory
if ($WeChatEdition -and !$PSBoundParameters.ContainsKey('OutputDirectory')) { $outDir = Join-Path $PSScriptRoot 'WeChatEdition' }
[void](New-Item -ItemType Directory -Force -Path $outDir)
$outDir = (Resolve-Path -LiteralPath $outDir).Path
. (Join-Path $PSScriptRoot 'packaging/WebView2.ps1')
Restore-StillLyricsWebView2 -Destination $outDir -PackagePath $WebView2Package
$sourceDir = Join-Path $PSScriptRoot 'src'
$sources = (Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Filter '*.cs' | Sort-Object Name, FullName).FullName
if ($CompactPreview) {
    if ($WeChatEdition -or !$PSBoundParameters.ContainsKey('OutputDirectory')) { throw 'Use a separate OutputDirectory for the desktop preview.' }
    $sources += '/define:COMPACT_PREVIEW'
    $sources += (Join-Path $PSScriptRoot 'design/compact-v1/CompactPreview.cs')
}
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Net.Http.dll','System.Xml.dll','System.Xml.Linq.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll','WPF\WindowsBase.dll') |
    ForEach-Object { '/reference:' + (Join-Path $fx $_) }
$refs += @('System.Runtime.dll','System.Runtime.WindowsRuntime.dll','System.Runtime.InteropServices.WindowsRuntime.dll') |
    ForEach-Object { '/reference:' + (Join-Path $fx $_) }
$refs += @('Windows.Foundation.winmd','Windows.Media.winmd','Windows.Storage.winmd','Windows.UI.winmd','Windows.ApplicationModel.winmd') |
    ForEach-Object { '/reference:' + (Join-Path "$env:WINDIR\System32\WinMetadata" $_) }
$refs += @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll') |
    ForEach-Object { '/reference:' + (Join-Path $outDir $_) }
$panel = Join-Path $sourceDir 'Listening/Panel'
$resources = @('index.html','panel.css','panel.js','art.js','nightfall.png') |
    ForEach-Object { '/resource:' + (Join-Path $panel $_) + ',StillLyrics.Panel.' + $_ }
$reports = Join-Path $sourceDir 'Listening/Reports/ui'
$resources += @('index.html','reports.css','reports.js','poster.js','insights.js','encode.js','story.js','motion.js') |
    ForEach-Object { '/resource:' + (Join-Path $reports $_) + ',StillLyrics.Reports.' + $_ }
$manifest = [xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'packaging/AppxManifest.xml'))
$version = [version]$manifest.Package.Identity.Version
$metadata = Join-Path ([IO.Path]::GetTempPath()) ('StillLyrics-Version-' + [Guid]::NewGuid().ToString('N') + '.cs')
$versionAttribute = '[assembly: System.Reflection.AssemblyVersion("' + $version + '")]'
try {
    [IO.File]::WriteAllText($metadata, $versionAttribute)
    & (Join-Path $fx 'csc.exe') /nologo /optimize+ /utf8output /codepage:65001 /target:winexe /platform:x64 ("/win32manifest:" + (Join-Path $sourceDir 'app.manifest')) ("/out:" + (Join-Path $outDir 'StillLyrics.exe')) @refs @resources @sources $metadata
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
} finally { if (Test-Path -LiteralPath $metadata) { Remove-Item -LiteralPath $metadata } }
if ($WeChatEdition) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'packaging/AppxManifest.xml') -Destination $outDir -Force
    $assetDir = Join-Path $outDir 'Assets'
    [void](New-Item -ItemType Directory -Force -Path $assetDir)
    Add-Type -AssemblyName System.Drawing
    foreach ($entry in @{ StoreLogo = 50; Square44 = 44; Square150 = 150 }.GetEnumerator()) {
        $size = [int]$entry.Value
        $bitmap = [Drawing.Bitmap]::new($size, $size)
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $graphics.ScaleTransform($size / 32.0, $size / 32.0)
            $graphics.FillEllipse([Drawing.Brushes]::MediumAquamarine, 1, 6, 20, 20)
            $graphics.FillEllipse([Drawing.Brushes]::MediumAquamarine, 11, 6, 20, 20)
            $graphics.FillRectangle([Drawing.Brushes]::MediumAquamarine, 10, 6, 12, 20)
            foreach ($bar in @(10, 16, 22)) {
                $height = if ($bar -eq 16) { 12 } else { 7 }
                $graphics.FillRectangle([Drawing.Brushes]::Black, $bar - 1, (32 - $height) / 2, 2, $height)
            }
            $bitmap.Save((Join-Path $assetDir ($entry.Key + '.png')), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $graphics.Dispose(); $bitmap.Dispose() }
    }
}
if ($Check -or $WindowCheck -or $OnlineCheck -or $FrostCheck -or $FrameCheck) {
    # Run beside the DLLs, then remove the test executable before creating the MSIX.
    $testExe = Join-Path $outDir ('StillLyricsCheck-' + [Guid]::NewGuid().ToString('N') + '.exe')
    try {
        $tests = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'tests') -File -Filter '*.cs' | Sort-Object Name).FullName
        [IO.File]::WriteAllText($metadata, $versionAttribute)
        & (Join-Path $fx 'csc.exe') /nologo /optimize+ /codepage:65001 /target:exe /platform:x64 /main:StillLyrics.TimingCheck ("/win32manifest:" + (Join-Path $sourceDir 'app.manifest')) ("/out:" + $testExe) @refs @resources @sources @tests $metadata
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        & (Join-Path $PSScriptRoot 'tests\LauncherRegression.ps1')
        $options = @()
        if ($WindowCheck) { $options += '--window' }
        if ($FrameCheck) { $options += '--frames' }
        if ($FrostCheck) { $options += '--frost' }
        if ($OnlineCheck) { $options += '--online' }
        & $testExe @options
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    } finally {
        if (Test-Path -LiteralPath $metadata) { Remove-Item -LiteralPath $metadata }
        if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe }
    }
}
if ($WeChatEdition -and $MakeAppx) {
    & $MakeAppx pack /d $outDir /p $PackagePath /o
    if ($LASTEXITCODE -ne 0) { throw 'MSIX packaging failed.' }
}
