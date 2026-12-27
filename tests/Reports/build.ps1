param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$src = Join-Path $root 'src'
$reports = Join-Path $src 'Listening\Reports'
$out = Join-Path $root 'dist\NativeVisuals\reports'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$app = Join-Path $out 'app'
$logs = Join-Path $out 'logs'
$checks = Join-Path $out 'checks'
New-Item -ItemType Directory -Force -Path $app,$logs | Out-Null
$shared = @('Listening\ListeningHistory', 'Listening\ListeningStats', 'Listening\ListeningStore',
    'Listening\ListeningTracker', 'Listening\SpotifyHistory', 'Playback\Playback', 'Playback\SpotifyTrackId',
    'Lyrics\Catalog', 'Lyrics\CatalogHttp', 'Lyrics\Lyrics', 'Lyrics\Ttml', 'Lyrics\SpotifyCatalog', 'Lyrics\CommunityCatalog') |
    ForEach-Object { "$src\$_.cs" }
$refs = @('System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Web.Extensions',
    'System.Net.Http','System.Xml','System.Xml.Linq', 'WPF\UIAutomationClient', 'WPF\UIAutomationTypes', 'WPF\WindowsBase') |
    ForEach-Object { "/r:$fx\$_.dll" }
$common = @('/nologo','/optimize+','/platform:x64','/utf8output','/codepage:65001') + $refs +
    $shared + "$reports\ReportAnalysis.cs" + "$reports\ReportDescription.cs"
$window = $common + @("/win32manifest:$src\app.manifest", "$src\NativeFrame.cs",
    "$src\Listening\ListeningChart.cs", "$src\Listening\Nightfall.cs")
$window += (Get-ChildItem -LiteralPath $reports -File -Filter '*.cs' |
    Where-Object { $_.BaseName -notin @('ReportAnalysis','ReportDescription') }).FullName
$assets = @("/resource:$src\Listening\Panel\nightfall.png,StillLyrics.Panel.nightfall.png")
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
    Build-ReportProgram Smoke $checks (@('/target:exe') + $window + $assets + "$PSScriptRoot\Smoke.cs")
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
