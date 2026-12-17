# Exercise the actual launcher with local stubs. No package, installer or Explorer process is started.
$ErrorActionPreference = 'Stop'
$packaging = Join-Path (Split-Path $PSScriptRoot -Parent) 'packaging'
$launcher = Join-Path $packaging 'StartRegistered.ps1'
$manifestPath = Join-Path $packaging 'AppxManifest.xml'
$identity = ([xml][IO.File]::ReadAllText($manifestPath)).Package.Identity

# A clean checkout has no build output. Supply the source manifest and simulate an available MSIX.
function Join-LauncherTestPath($Path, $ChildPath) {
    if ($ChildPath -eq 'WeChatEdition/AppxManifest.xml') { return $manifestPath }
    Microsoft.PowerShell.Management\Join-Path $Path $ChildPath
}
function Test-LauncherPackagePath($LiteralPath) { return $LiteralPath.EndsWith('StillLyrics.WeChatEdition.msix') }
function Get-LauncherTestProcess { }
function Stop-LauncherTestInstall { throw 'Unexpected install attempt' }
function Get-LauncherTestPackage($Name) {
    $version = if ($calls.Install) { $after } else { $before }
    if ($version) {
        [pscustomobject]@{ Publisher = $identity.Publisher; Version = $version; PackageFamilyName = 'test' }
    }
}
function Invoke-LauncherTestProcess($FilePath, $ArgumentList, $Verb, [switch]$PassThru, [switch]$Wait) {
    if ($Verb -eq 'RunAs') {
        $calls.Install = $true
        return [pscustomobject]@{ ExitCode = 0 }
    }
    if ($FilePath -ne 'explorer.exe' -or $ArgumentList -ne 'shell:AppsFolder\test!Island') { throw 'Unexpected launch' }
    $calls.Launch = $true
}

function Test-Registration($before, $after, $install, $launch) {
    Set-Alias -Scope Local -Name Start-Process -Value Invoke-LauncherTestProcess
    Set-Alias -Scope Local -Name Add-AppxPackage -Value Stop-LauncherTestInstall
    Set-Alias -Scope Local -Name Get-AppxPackage -Value Get-LauncherTestPackage
    Set-Alias -Scope Local -Name Get-Process -Value Get-LauncherTestProcess
    Set-Alias -Scope Local -Name Join-Path -Value Join-LauncherTestPath
    Set-Alias -Scope Local -Name Test-Path -Value Test-LauncherPackagePath
    $calls = @{ Install = $false; Launch = $false }
    $failure = $null
    try { & $launcher } catch { $failure = $_.Exception.Message }
    if ($calls.Install -ne $install -or $calls.Launch -ne $launch -or [bool]$failure -eq $launch) {
        throw "Unexpected launcher result ($before -> $after): $failure"
    }
    if (!$launch -and $after -and (!$failure.Contains($after) -or !$failure.Contains($identity.Version))) {
        throw "Missing version details: $failure"
    }
}

$target = $identity.Version
Test-Registration '0.0.0.0' '0.0.0.0' $true $false
Test-Registration '0.0.0.0' $target $true $true
Test-Registration $null $target $true $true
Test-Registration $null $null $true $false
Test-Registration $target $target $false $true
Test-Registration '65535.0.0.0' '65535.0.0.0' $false $true
Write-Output 'Launcher registration checks passed.'
