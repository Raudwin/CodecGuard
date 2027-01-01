[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[a-zA-Z0-9.]+)?$')]
    [string]$Version = '0.1.0-beta.15',
    [string]$Compiler,
    [switch]$ExperimentalCodecs,
    [switch]$TestPackage
)
$ErrorActionPreference = 'Stop'
if ($ExperimentalCodecs -and !$PSBoundParameters.ContainsKey('Version')) {
    $Version = '0.1.0-experimental.2'
}
if (($ExperimentalCodecs -and $Version -cnotmatch '^\d+\.\d+\.\d+-experimental\.\d+$') -or
    (!$ExperimentalCodecs -and $Version -match 'experimental')) {
    throw 'Experimental packages need -ExperimentalCodecs and an x.y.z-experimental.N version.'
}
$root = Split-Path $PSScriptRoot
if (!$Compiler) {
    $Compiler = @(
        "$root\artifacts\tools\inno7\ISCC.exe"
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
        "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe"
        [IO.Path]::Combine([Environment]::GetFolderPath('ProgramFilesX86'),'Inno Setup 7','ISCC.exe')
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
}
if (!$Compiler -or !(Test-Path -LiteralPath $Compiler -PathType Leaf)) {
    throw 'Install Inno Setup 7 or pass -Compiler with the full path to ISCC.exe.'
}
$stage = Join-Path $root ('artifacts\installer\stage-' + [guid]::NewGuid().ToString('N'))
$dest = Join-Path $root 'artifacts\installer'
$numeric = ($Version -split '-')[0]
try {
    foreach ($project in 'Tray','Trace') {
        $output = if ($project -eq 'Tray') { $stage } else { Join-Path $stage 'Trace' }
        & dotnet publish "$root\src\CodecGuard.$project\CodecGuard.$project.csproj" -c Release -r win-x64 --self-contained false -o $output "-p:Version=$Version" "-p:ExperimentalCodecs=$([bool]$ExperimentalCodecs)" -p:DebugType=None -p:DebugSymbols=false
        if ($LASTEXITCODE) { throw "Publish failed for $project" }
    }
    $defines = @("/DAppVersion=$Version","/DNumericVersion=$numeric","/DPayload=$stage","/O$dest")
    if ($ExperimentalCodecs) { $defines += '/DExperimentalCodecs' }
    if ($TestPackage) { $defines += '/DInstallerTest' }
    & $Compiler /Q @defines "$PSScriptRoot\CodecGuard.iss"
    if ($LASTEXITCODE) { throw 'Inno Setup compilation failed.' }
} finally {
    # Only remove the unique publish directory allocated for this build.
    if (Test-Path -LiteralPath $stage) {
        $item = Get-Item -LiteralPath $stage
        if ($item.Parent.FullName -ne $dest -or $item.Name -notmatch '^stage-[0-9a-f]{32}$' -or
            ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected staging path $stage"
        }
        Remove-Item -LiteralPath $item.FullName -Recurse -Force
    }
}
$prefix = if ($TestPackage) { 'TestOnly-' } else { '' }
$setup = Get-Item -LiteralPath (Join-Path $dest "$($prefix)CodecGuard-$Version-win-x64.exe")
$hash = (Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $($setup.Name)" | Set-Content -LiteralPath "$($setup.FullName).sha256" -Encoding ASCII
$setup | Select-Object FullName, Length
