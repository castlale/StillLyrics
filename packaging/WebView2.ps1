# Only the x64 loader and the two .NET Framework assemblies are required at runtime.
$webView2Files = [ordered]@{
    'Microsoft.Web.WebView2.Core.dll'     = 'lib/net462/Microsoft.Web.WebView2.Core.dll'
    'Microsoft.Web.WebView2.WinForms.dll' = 'lib/net462/Microsoft.Web.WebView2.WinForms.dll'
    'WebView2Loader.dll'                  = 'runtimes/win-x64/native/WebView2Loader.dll'
    'WebView2-LICENSE.txt'                = 'LICENSE.txt'
    'WebView2-NOTICE.txt'                 = 'NOTICE.txt'
}

function Get-StillLyricsDigest([string]$FilePath) {
    $stream = [IO.File]::OpenRead($FilePath)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
    finally { $stream.Dispose(); $sha.Dispose() }
}

function Restore-StillLyricsWebView2([string]$Destination, [string]$PackagePath) {
    $version = '1.0.4402.50'
    $digest = 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
    if (!$PackagePath) {
        $cache = Join-Path (Split-Path $PSScriptRoot -Parent) 'dist/sdk'
        $name = "microsoft.web.webview2.$version.nupkg"
        $PackagePath = Join-Path $cache $name
        if (!(Test-Path -LiteralPath $PackagePath)) {
            [void][IO.Directory]::CreateDirectory($cache)
            $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/$name"
            $temp = Join-Path $cache ([Guid]::NewGuid().ToString('N') + '.download')
            try {
                Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $temp -TimeoutSec 90
                if ((Get-StillLyricsDigest $temp) -ne $digest) { throw 'WebView2 SDK download hash mismatch.' }
                [IO.File]::Move($temp, $PackagePath)
            } finally {
                if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
            }
        }
    }
    $package = (Resolve-Path -LiteralPath $PackagePath).Path
    if ((Get-StillLyricsDigest $package) -ne $digest) { throw "WebView2 SDK hash mismatch: $package" }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        foreach ($file in $webView2Files.Keys) {
            $entry = $archive.GetEntry($webView2Files[$file])
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $Destination $file), $true)
        }
    } finally { $archive.Dispose() }
}
