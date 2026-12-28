# Invoke on a disposable worker only. Never use an existing installation or personal data.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installer tests require a disposable GitHub-hosted runner.'
}
$setup = (Resolve-Path 'artifacts/Pulse-Setup.exe').Path
$folder = Join-Path $env:RUNNER_TEMP 'Тест Pulse 1.2'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PulseMonitor'
$desktop = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Pulse.lnk'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Pulse.lnk'
$profilePath = Join-Path $env:LOCALAPPDATA 'PulseMonitor'
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
$sourceHash = (Get-FileHash 'artifacts/publish/Pulse.exe').Hash
foreach ($path in @($folder, $key, $desktop, $menu, $profilePath)) {
    if (Test-Path -LiteralPath $path) { throw "Expected a clean worker, found $path" }
}
function Assert-Pulse([bool]$ok, [string]$message) {
    if (!$ok) { throw $message }
}
function Install-Pulse([int]$onDesktop, [int]$inMenu) {
    $flags = "/S /DESKTOP=$onDesktop /STARTMENU=$inMenu /D=$folder"
    $proc = Start-Process -FilePath $setup -ArgumentList $flags -Wait -PassThru
    if ($proc.ExitCode -ne 0) {
        Get-Content -LiteralPath "$env:TEMP\Pulse-Setup-test.log" -ErrorAction SilentlyContinue
        throw "Setup failed with exit code $($proc.ExitCode)"
    }
    Assert-Pulse ((Get-ItemProperty $key).InstallLocation -eq $folder) 'Wrong installation path'
    Assert-Pulse ((Get-FileHash $exe).Hash -eq $sourceHash) 'Installed binary differs from published app'
    Assert-Pulse ((Get-ItemProperty $key).UninstallString -eq ('"' + $remove + '"')) 'Uninstaller not registered'
    Assert-Pulse ((Test-Path $desktop) -eq [bool]$onDesktop) 'Unexpected desktop shortcut state'
    Assert-Pulse ((Test-Path $menu) -eq [bool]$inMenu) 'Unexpected Start menu shortcut state'
    $shell = New-Object -ComObject Shell.Application
    foreach ($path in @($desktop, $menu)) {
        if (Test-Path $path) {
            $item = $shell.NameSpace((Split-Path $path)).ParseName('Pulse.lnk')
            Assert-Pulse ($item.GetLink.Path -eq $exe) "Invalid target in $path"
        }
    }
    Write-Host "Install OK, desktop=$onDesktop, start=$inMenu"
}
function Uninstall-Pulse {
    $proc = Start-Process -FilePath $remove -ArgumentList '/S' -WorkingDirectory $env:RUNNER_TEMP -Wait -PassThru
    $limit = (Get-Date).AddSeconds(30)
    while ((Test-Path $key) -and (Get-Date) -lt $limit) {
        if (Test-Path "$env:TEMP\Pulse-Setup-test.log") {
            Get-Content -LiteralPath "$env:TEMP\Pulse-Setup-test.log"
            throw 'Uninstall failed'
        }
        Start-Sleep -Milliseconds 250
    }
    foreach ($path in @($exe, $remove, $key, $desktop, $menu)) {
        Assert-Pulse (!(Test-Path -LiteralPath $path)) "Leftover $path"
    }
}

Install-Pulse 1 0
Install-Pulse 0 1
Install-Pulse 0 0
Install-Pulse 1 1
$testReport = Join-Path $folder 'Report.csv'
Set-Content -LiteralPath $testReport 'preserve this'
$installed = Start-Process -FilePath $exe -ArgumentList '--basic' -PassThru
try {
    $limit = (Get-Date).AddSeconds(30)
    do {
        Start-Sleep -Milliseconds 500
        $installed.Refresh()
        if ($installed.HasExited) { throw 'Installed app exited early' }
    } until ($installed.MainWindowTitle.StartsWith('Pulse') -or (Get-Date) -gt $limit)
    Assert-Pulse ($installed.MainWindowTitle.StartsWith('Pulse')) 'No installed application window'
} finally {
    if (!$installed.HasExited) {
        $null = $installed.CloseMainWindow()
        if (!$installed.WaitForExit(15000)) { $installed.Kill(); throw 'Installed application did not close' }
    }
}
foreach ($name in @('WebView2','WebView2-Admin')) {
    $cache = Join-Path $profilePath "$name\EBWebView\Default\Cache"
    $null = New-Item -ItemType Directory -Force -Path $cache
    Set-Content -LiteralPath "$cache\cache.dat" 'test'
}
$bundleId = (Get-ItemProperty $key).Bundles | Select-Object -First 1
$bundle = Join-Path ([IO.Path]::GetTempPath()) ".net\Pulse\$bundleId"
Assert-Pulse (Test-Path -LiteralPath $bundle) "Bundle not extracted to $bundle"
Uninstall-Pulse
Assert-Pulse (!(Test-Path $profilePath)) 'WebView2 profiles were not removed'
Assert-Pulse (!(Test-Path $bundle)) 'Native bundle cache was not removed'
Assert-Pulse ((Get-Content $testReport) -eq 'preserve this') 'Unrelated file changed'
Assert-Pulse (Test-Path $setup) 'Silent operation removed the download without consent'
Write-Host 'Uninstaller removed app, shortcuts, profiles, native cache and registry, preserving unrelated files.'

$folder = Join-Path $env:RUNNER_TEMP 'Prior empty folder'
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
$null = New-Item -ItemType Directory -Path $folder
Install-Pulse 0 0
Uninstall-Pulse
Assert-Pulse (Test-Path $folder) 'Pre-existing empty directory was deleted'
