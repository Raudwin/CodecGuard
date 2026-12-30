#Requires -RunAsAdministrator
[CmdletBinding()]
param([ValidatePattern('^\d+\.\d+\.\d+(-[a-zA-Z0-9.]+)?$')][string]$Version = '0.1.0-beta.10')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts\installer'
$installer = Get-Item -LiteralPath "$out\TestOnly-CodecGuard-$Version-win-x64.exe"
$name = 'CodecGuard Setup Test'
if ($installer.VersionInfo.ProductName.Trim() -ne $name) { throw 'Expected an isolated test installer.' }
$directory = "$env:ProgramFiles\$name"
$uninstall = "$directory\unins000.exe"
$entry = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Raudwin.CodecGuard.SetupTest_is1'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$desktopLink = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$name.lnk"
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$data = "$env:LOCALAPPDATA\$name"
$profile = "$data\profiles.json"
$progressFile = "$data\quick-start.json"
$taskName = "$name Trace"
$service = New-Object -ComObject Schedule.Service
$service.Connect()
$folder = $service.GetFolder('\')

function Get-TestStartup {
    (Get-Item -LiteralPath $run).GetValue($name)
}

function Find-TestTask {
    $folder.GetTasks(1) | Where-Object { $_.Name -eq $taskName }
}

function Assert-TestResult($Condition, $Message) {
    if (!$Condition) { throw $Message }
}

function Invoke-SetupStep($Step, $Arguments = '', $Program = $installer.FullName, [switch]$ExpectFailure) {
    Write-Output "Testing $Step"
    $options = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /LOG=""$out\$Step.log"" $Arguments"
    $proc = Start-Process -FilePath $Program -ArgumentList $options -WindowStyle Hidden -PassThru -Wait
    $expectedCode = if ($ExpectFailure) { 7 } else { 0 }
    if ($proc.ExitCode -ne $expectedCode -or (Select-String -LiteralPath "$out\$Step.log" -Pattern 'Exception message:' -Quiet)) {
        throw "$Step returned $($proc.ExitCode), see $out\$Step.log"
    }
}

function Assert-CleanInstallState {
    foreach ($path in $directory,$entry,$shortcut,$desktopLink) {
        Assert-TestResult (!(Test-Path -LiteralPath $path)) "Unexpected test artifact $path"
    }
    Assert-TestResult ($null -eq (Get-TestStartup)) 'Unexpected test startup value'
    Assert-TestResult ($null -eq (Find-TestTask)) 'Unexpected test helper task'
}

function Assert-Installation([bool]$Startup, [bool]$Desktop = $false) {
    Assert-TestResult ((Test-Path -LiteralPath $desktopLink) -eq $Desktop) 'Unexpected desktop shortcut state'
    if ($Desktop) {
        $link = (New-Object -ComObject WScript.Shell).CreateShortcut($desktopLink)
        Assert-TestResult ($link.TargetPath -eq "$directory\CodecGuard.Tray.exe" -and !$link.Arguments) 'Wrong desktop target'
    }
    foreach ($path in "$directory\CodecGuard.Tray.exe","$directory\Trace\CodecGuard.Trace.exe",
        "$directory\CodecGuard.LICENSE.txt","$directory\BluetoothAudioSwitch.LICENSE.txt",
        "$directory\Trace\amd64\KernelTraceControl.dll",$uninstall,$entry,$shortcut) {
        Assert-TestResult (Test-Path -LiteralPath $path) "Missing $path"
    }
    $expected = if ($Startup) { """$directory\CodecGuard.Tray.exe"" --tray" }
    Assert-TestResult ((Get-TestStartup) -eq $expected) "Unexpected startup value, expected '$expected'"
    $task = Find-TestTask
    Assert-TestResult ($null -ne $task) 'Helper task missing'
    $def = $task.Definition
    Assert-TestResult ($def.Triggers.Count -eq 0 -and $def.Actions.Count -eq 1) 'Unexpected triggers or actions'
    $action = $def.Actions.Item(1)
    Assert-TestResult ($action.Path -eq "$directory\Trace\CodecGuard.Trace.exe" -and
        $action.WorkingDirectory -eq "$directory\Trace" -and !$action.Arguments) 'Wrong task command'
    Assert-TestResult ($def.Principal.RunLevel -eq 1 -and $def.Principal.LogonType -eq 3 -and
        $def.Principal.UserId -in $service.ConnectedUser,([Security.Principal.WindowsIdentity]::GetCurrent().Name)) 'Wrong principal'
    $settings = $def.Settings
    Assert-TestResult ($settings.Enabled -and $settings.AllowDemandStart -and !$settings.DisallowStartIfOnBatteries -and
        !$settings.StopIfGoingOnBatteries -and $settings.ExecutionTimeLimit -eq 'PT0S' -and
        $settings.MultipleInstances -eq 2) 'Wrong helper settings'
    Assert-TestResult ((Get-Content -LiteralPath $profile -Raw).Trim() -eq '{}') 'Preferences changed'
    Assert-TestResult ((Get-Content -LiteralPath $progressFile -Raw).Trim() -eq '{"Version":1,"Step":5}') 'Quick start progress changed'
}

Assert-CleanInstallState
if (Test-Path -LiteralPath $data) { throw "Test data already exists at $data" }
New-Item -ItemType Directory -Path $data | Out-Null
try {
    Set-Content -LiteralPath $profile -Value '{}' -Encoding ASCII
    Set-Content -LiteralPath $progressFile -Value '{"Version":1,"Step":5}' -Encoding ASCII
    Invoke-SetupStep wrongpath "/DIR=""$directory-override""" -ExpectFailure
    Assert-CleanInstallState
    $conflict = 'CodecGuard test placeholder'
    try {
        New-ItemProperty -LiteralPath $run -Name $name -Value $conflict | Out-Null
        Invoke-SetupStep conflict -ExpectFailure
        Assert-TestResult ((Get-TestStartup) -eq $conflict) 'Existing command overwritten'
    } finally {
        if ((Get-TestStartup) -eq $conflict) { Remove-ItemProperty -LiteralPath $run -Name $name }
    }
    Assert-CleanInstallState
    Invoke-SetupStep install
    Assert-Installation $false
    Invoke-SetupStep enable '/TASKS="startup,desktopicon"'
    Assert-Installation $true $true
    Invoke-SetupStep upgrade
    Assert-Installation $true $true
    Invoke-SetupStep optout '/MERGETASKS="!startup,!desktopicon"'
    Assert-Installation $false
    Invoke-SetupStep optin '/TASKS="startup"'
    Assert-Installation $true
    Remove-ItemProperty -LiteralPath $run -Name $name
    Invoke-SetupStep disabled
    Assert-Installation $false
    Invoke-SetupStep reenable '/TASKS="startup,desktopicon"'
    Assert-Installation $true $true
} finally {
    if (Test-Path -LiteralPath $uninstall) { Invoke-SetupStep uninstall '' $uninstall }
    $kept = Test-Path -LiteralPath $profile
    $keptProgress = Test-Path -LiteralPath $progressFile
    if ($keptProgress) { Remove-Item -LiteralPath $progressFile }
    if ($kept) { Remove-Item -LiteralPath $profile }
    [IO.Directory]::Delete($data, $false)
}
Assert-TestResult $kept 'Silent uninstall removed preferences'
Assert-TestResult $keptProgress 'Silent uninstall removed quick start progress'
Assert-CleanInstallState
Write-Output 'Installer smoke tests passed.'
