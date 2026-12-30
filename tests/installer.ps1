# Invoke on a disposable worker only. Never use an existing installation or personal data.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installer tests require a disposable GitHub-hosted runner.'
}
$setup = (Resolve-Path 'artifacts/Pulse-Setup.exe').Path
$folder = Join-Path $env:RUNNER_TEMP 'Тест Pulse 1.16.0'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PulseMonitor'
$desktop = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Pulse.lnk'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Pulse.lnk'
$preferences = 'HKCU:\Software\PulseMonitor'
$profilePath = Join-Path $env:LOCALAPPDATA 'PulseMonitor'
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
$sourceHash = (Get-FileHash 'artifacts/publish/Pulse.exe').Hash
foreach ($path in @($folder, $key, $desktop, $menu, $profilePath, $preferences)) {
    if (Test-Path -LiteralPath $path) { throw "Expected a clean worker, found $path" }
}
function Assert-Pulse([bool]$ok, [string]$message) {
    if (!$ok) { throw $message }
}
function Assert-PulseInstallation([int]$onDesktop, [int]$inMenu) {
    $registration = Get-ItemProperty $key
    Assert-Pulse ($registration.InstallLocation -eq $folder) 'Wrong installation path'
    Assert-Pulse ($registration.DisplayIcon -eq ('"' + $exe + '",0')) 'Wrong application icon path'
    Assert-Pulse ((Get-FileHash $exe).Hash -eq $sourceHash) 'Installed binary differs from published app'
    Assert-Pulse ((Get-FileHash $remove).Hash -eq $registration.UninstallerHash) 'Missing or invalid uninstaller'
    Assert-Pulse ($registration.UninstallString -eq ('"' + $remove + '"')) 'Uninstaller not registered'
    Assert-Pulse ($registration.QuietUninstallString -eq ('"' + $remove + '" /S')) 'Wrong silent removal path'
    Assert-Pulse ((Test-Path $desktop) -eq [bool]$onDesktop) 'Unexpected desktop shortcut state'
    Assert-Pulse ((Test-Path $menu) -eq [bool]$inMenu) 'Unexpected Start menu shortcut state'
    $shell = New-Object -ComObject Shell.Application
    foreach ($path in @($desktop, $menu)) {
        if (Test-Path $path) {
            $item = $shell.NameSpace((Split-Path $path)).ParseName('Pulse.lnk')
            Assert-Pulse ($item.GetLink.Path -eq $exe) "Invalid target in $path"
        }
    }
}
function Install-Pulse([int]$onDesktop, [int]$inMenu, [switch]$UseRegistration) {
    $flags = if ($UseRegistration) { '/S' } else { "/S /DESKTOP=$onDesktop /STARTMENU=$inMenu /D=$folder" }
    $proc = Start-Process -FilePath $setup -ArgumentList $flags -Wait -PassThru
    if ($proc.ExitCode -ne 0) {
        Get-Content -LiteralPath "$env:TEMP\Pulse-Setup-test.log" -ErrorAction SilentlyContinue
        throw "Setup failed with exit code $($proc.ExitCode)"
    }
    Assert-PulseInstallation $onDesktop $inMenu
    if (!(Test-Path 'artifacts/UninstallPulse.exe')) {
        Copy-Item -LiteralPath $remove -Destination 'artifacts/UninstallPulse.exe'
    }
    Write-Host "Install OK, desktop=$onDesktop, start=$inMenu, flags=$flags"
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

# A fresh run without /D uses the normal per-user default.
$custom = $folder
$folder = Join-Path $env:LOCALAPPDATA 'Programs\Pulse'
Assert-Pulse (!(Test-Path $folder)) 'Default install folder already exists'
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
Install-Pulse 1 1 -UseRegistration
Uninstall-Pulse
$folder = $custom
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
Install-Pulse 1 0
$null = New-Item -Path $preferences
$prefData = '{"theme":"light","motion":false,"unit":"C","rate":2000}'
Set-ItemProperty -Path $preferences -Name Preferences -Value $prefData
$tuning = @{}
foreach ($field in (Get-Content 'ui/tuning.json' -Raw | ConvertFrom-Json)) {
    $tuning[$field.id] = $field.min
}
$tuningData = ConvertTo-Json -InputObject $tuning -Compress
Set-ItemProperty -Path $preferences -Name TuningProfile -Value $tuningData
Set-ItemProperty -Path $preferences -Name VerifiedProfile -Value 'test-profile'
Set-ItemProperty $key DisplayVersion '1.8.2'
Install-Pulse 1 0 -UseRegistration
Assert-Pulse ((Get-ItemProperty $key).DisplayVersion -eq '1.16.0') 'Upgrade version not registered'
Assert-Pulse ((Get-ItemProperty $preferences).VerifiedProfile -eq 'test-profile') 'Profile lost during upgrade'
Set-ItemProperty $key DisplayVersion '99.0.0'
$older = Start-Process -FilePath $setup -ArgumentList '/S' -Wait -PassThru
Assert-Pulse ($older.ExitCode -ne 0 -and (Get-ItemProperty $key).DisplayVersion -eq '99.0.0') 'Downgrade accepted'
Assert-PulseInstallation 1 0
Set-ItemProperty $key DisplayVersion '1.16.0'
Write-Host 'Quick update, retained profile and downgrade guard OK'
Install-Pulse 0 1
Install-Pulse 0 1 -UseRegistration
Install-Pulse 0 0
Install-Pulse 1 1
$testReport = Join-Path $folder 'Report.csv'
Set-Content -LiteralPath $testReport 'preserve this'

# A conflicting destination must not replace the original installation or the unrelated executable.
$conflict = Join-Path $env:RUNNER_TEMP 'Occupied Pulse folder'
$null = New-Item -ItemType Directory -Path $conflict
$foreign = Join-Path $conflict 'Pulse.exe'
Set-Content -LiteralPath $foreign 'unrelated binary'
$foreignHash = (Get-FileHash $foreign).Hash
$log = Join-Path $env:TEMP 'Pulse-Setup-test.log'
Assert-Pulse (!(Test-Path $log)) 'Unexpected error before conflict test'
$rejected = Start-Process -FilePath $setup -ArgumentList "/S /DESKTOP=0 /STARTMENU=0 /D=$conflict" -Wait -PassThru
Assert-Pulse ($rejected.ExitCode -ne 0) 'Setup accepted a foreign Pulse.exe'
if (Test-Path $log) { Remove-Item -LiteralPath $log }
Assert-Pulse ((Get-FileHash $foreign).Hash -eq $foreignHash) 'Foreign Pulse.exe changed'
Assert-Pulse (!(Test-Path "$conflict\UninstallPulse.exe")) 'Partial installation after rejection'
Assert-PulseInstallation 1 1

# Replacing an unrecognised uninstaller requires consent. The in-place
# update must roll back even though the first executable has already been staged.
Set-Content -LiteralPath $remove 'unrecognised file'
$rejected = Start-Process -FilePath $setup -ArgumentList '/S' -Wait -PassThru
Assert-Pulse ($rejected.ExitCode -ne 0) 'Changed file replaced without confirmation'
if (Test-Path $log) { Remove-Item -LiteralPath $log }
Assert-Pulse ((Get-Content $remove) -eq 'unrecognised file') 'Original file lost'
Assert-Pulse ((Get-FileHash $exe).Hash -eq $sourceHash) 'Application not restored after rollback'
Assert-Pulse (@(Get-ChildItem -LiteralPath $folder -Filter '*.bak').Count -eq 0) 'Rollback left a backup'

# Simulate a missing uninstaller, then a stale registration with both executables missing.
Remove-Item -LiteralPath $remove
Install-Pulse 1 1 -UseRegistration
Remove-Item -LiteralPath $exe,$remove
Install-Pulse 1 1 -UseRegistration

$prior = $folder
$folder = Join-Path $env:RUNNER_TEMP 'Перенос Pulse'
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
Install-Pulse 1 1
Assert-Pulse (!(Test-Path "$prior\Pulse.exe") -and !(Test-Path "$prior\UninstallPulse.exe")) 'Old binaries left after move'
Assert-Pulse ((Get-Content $testReport) -eq 'preserve this') 'Moving Pulse damaged the original report'
Assert-Pulse ((Get-ItemProperty $preferences).Preferences -eq $prefData) 'Update, repair or move reset preferences'
Assert-Pulse ((Get-ItemProperty $preferences).VerifiedProfile -eq 'test-profile') 'Lost saved profile'
Assert-Pulse ((Get-ItemProperty $preferences).TuningProfile -eq $tuningData) 'Update, repair or move reset tuning profile'
Write-Host 'Custom folder reuse, conflict handling, registration repair and relocation OK.'

$newReport = Join-Path $folder 'Another report.csv'
Set-Content -LiteralPath $newReport 'preserve after removal'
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
Assert-Pulse (!(Test-Path $preferences)) 'Preferences or tuning profile left behind'
Assert-Pulse (!(Test-Path $profilePath)) 'WebView2 profiles were not removed'
Assert-Pulse (!(Test-Path $bundle)) 'Native bundle cache was not removed'
Assert-Pulse ((Get-Content $testReport) -eq 'preserve this') 'Unrelated file changed'
Assert-Pulse ((Get-Content $newReport) -eq 'preserve after removal') 'Uninstaller changed an unrelated file'
Assert-Pulse (Test-Path $setup) 'Silent operation removed the download without consent'
Write-Host 'Uninstaller removed app, shortcuts, profiles, native cache and registry, preserving unrelated files.'

$folder = Join-Path $env:RUNNER_TEMP 'Prior empty folder'
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
$null = New-Item -ItemType Directory -Path $folder
Install-Pulse 0 0
Uninstall-Pulse
Assert-Pulse (Test-Path $folder) 'Pre-existing empty directory was deleted'

# Exercise the real consent prompt on a disposable worker, using a copy of the installer.
$downloads = Join-Path $env:USERPROFILE 'Downloads'
$null = New-Item -ItemType Directory -Force -Path $downloads
$copy = Join-Path $downloads 'Pulse-Setup (1).exe'
$archive = Join-Path $downloads 'Pulse-Setup-Windows-x64.zip'
$other = Join-Path $downloads 'Pulse-custom.exe'
$mixed = Join-Path $downloads 'Pulse-mixed.zip'
Copy-Item -LiteralPath $setup -Destination $copy
Set-Content -LiteralPath $other 'preserve this too'
Compress-Archive -LiteralPath $copy -DestinationPath $archive -CompressionLevel NoCompression
Compress-Archive -LiteralPath $copy,$other -DestinationPath $mixed -CompressionLevel NoCompression
$first = Join-Path $env:RUNNER_TEMP 'Previous installer.exe'
Copy-Item -LiteralPath $setup -Destination $first
$setup = $first
$folder = Join-Path $env:RUNNER_TEMP 'Pulse from downloads'
$exe = Join-Path $folder 'Pulse.exe'
$remove = Join-Path $folder 'UninstallPulse.exe'
Install-Pulse 0 0
$setup = $copy
Install-Pulse 1 1

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class PulsePrompt {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")]
    static extern IntPtr GetDlgItem(IntPtr window, int id);
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    public static bool Confirm(int helperId) {
        var dialog = FindWindow("#32770", "Загрузки Pulse");
        int pid;
        if (dialog == IntPtr.Zero || GetWindowThreadProcessId(dialog, out pid) == 0 || pid != helperId)
            return false;
        var yes = GetDlgItem(dialog, 6);
        return yes != IntPtr.Zero && PostMessage(yes, 0xF5, IntPtr.Zero, IntPtr.Zero);
    }
}
'@
Start-Process -FilePath $remove -ArgumentList '/FROMPULSE' -WorkingDirectory $env:RUNNER_TEMP
$limit = (Get-Date).AddSeconds(30)
$confirmed = $false
do {
    Start-Sleep -Milliseconds 250
    $helper = Get-Process -Name 'Pulse.SetupSupport' -ErrorAction SilentlyContinue
    if ($helper -and !$confirmed) { $confirmed = [PulsePrompt]::Confirm($helper.Id) }
} until (!(Test-Path $key) -or (Get-Date) -gt $limit)
Assert-Pulse $confirmed 'No download consent prompt'
foreach ($path in @($first, $copy, $archive, $desktop, $menu, $key, $folder)) {
    Assert-Pulse (!(Test-Path -LiteralPath $path)) "Leftover after confirmation: $path"
}
Assert-Pulse ((Get-Content $other) -eq 'preserve this too') 'Unrecognized download changed'
Assert-Pulse (Test-Path $mixed) 'Archive with extra content was removed'
Write-Host 'Download cleanup confirmed, unrelated files and mixed archives preserved.'
