param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$src = Join-Path $root 'src'
$reports = Join-Path $src 'Listening\Reports'
$out = Join-Path $root 'dist\ListeningReports-03'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$app = Join-Path $out 'app'
$logs = Join-Path $out 'logs'
$checks = Join-Path $out 'checks'
New-Item -ItemType Directory -Force -Path $app,$logs | Out-Null
. "$root\packaging\WebView2.ps1"
# Require the local signed-off SDK, never download from a preview build.
$sdk = Join-Path $root 'dist\sdk\microsoft.web.webview2.1.0.4402.50.nupkg'
Restore-StillLyricsWebView2 -Destination $app -PackagePath $sdk
$shared = @('Listening\ListeningHistory', 'Listening\ListeningStats', 'Listening\ListeningStore',
    'Listening\ListeningTracker', 'Listening\SpotifyHistory', 'Playback\Playback', 'Playback\SpotifyTrackId',
    'Lyrics\Catalog', 'Lyrics\CatalogHttp', 'Lyrics\Lyrics', 'Lyrics\Ttml', 'Lyrics\SpotifyCatalog', 'Lyrics\CommunityCatalog') |
    ForEach-Object { "$src\$_.cs" }
$refs = @('System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Web.Extensions',
    'System.Net.Http','System.Xml','System.Xml.Linq', 'WPF\UIAutomationClient', 'WPF\UIAutomationTypes', 'WPF\WindowsBase') |
    ForEach-Object { "/r:$fx\$_.dll" }
$common = @('/nologo','/optimize+','/platform:x64','/utf8output','/codepage:65001') + $refs +
    $shared + "$reports\ReportAnalysis.cs"
$window = $common + @("/r:$app\Microsoft.Web.WebView2.Core.dll", "/r:$app\Microsoft.Web.WebView2.WinForms.dll",
    "/win32manifest:$src\app.manifest", "$reports\ReportWindow.cs")
$assets = @('index.html','reports.css','reports.js','poster.js','insights.js','story.js','motion.js','encode.js') |
    ForEach-Object { "/resource:$reports\ui\$_,StillLyrics.Reports.$_" }
$assets += @('art.js','nightfall.png') | ForEach-Object { "/resource:$src\Listening\Panel\$_,StillLyrics.Panel.$_" }
$launcher = @('/target:winexe', "$PSScriptRoot\Launcher.cs") + $window + $assets

function Build-ReportProgram([string]$Name,[string]$Destination,[string[]]$Inputs) {
    $log = Join-Path $logs "$Name-build.log"
    & "$fx\csc.exe" "/out:$Destination\$Name.exe" @Inputs *> $log
    if ($LASTEXITCODE) {
        Get-Content -LiteralPath $log -TotalCount 15
        throw "Build failed. See $log"
    }
}

if ($Test) {
    New-Item -ItemType Directory -Force -Path $checks | Out-Null
    Restore-StillLyricsWebView2 -Destination $checks -PackagePath $sdk
    Build-ReportProgram Smoke $checks (@('/target:exe') + $window + "$PSScriptRoot\Smoke.cs")
    Build-ReportProgram AnalysisTests $checks (@('/target:exe') + $common + "$PSScriptRoot\AnalysisTests.cs")
    $run = Start-Process -FilePath "$checks\AnalysisTests.exe" -WorkingDirectory $checks -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logs\analysis.log" -RedirectStandardError "$logs\analysis-error.log"
    # Keep a process handle while waiting on Windows PowerShell 5.1.
    $null = $run.Handle
    if (!$run.WaitForExit(30000)) {
        $run.Kill()
        throw 'Analysis tests timed out.'
    }
    $run.WaitForExit()
    if ($run.ExitCode -ne 0 -or !(Select-String -LiteralPath "$logs\analysis.log" -Pattern 'checks passed' -Quiet)) { throw "Analysis tests failed. See $logs\analysis-error.log" }
    Get-Content -LiteralPath "$logs\analysis.log" -Tail 5
    Build-ReportProgram NativeCheck $checks ($launcher + @('/define:CHECK', "$PSScriptRoot\NativeCheck.cs"))
}
Build-ReportProgram ListeningReports $app $launcher
Write-Output "Built $app\ListeningReports.exe"
