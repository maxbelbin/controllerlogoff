param([string]$VatsysExe)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Building from source needs the .NET 8 SDK or later. The supplied installer and DLL do not need the SDK.'
}
if (-not $VatsysExe) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\vatSys\bin\vatSys.exe",
        "$env:ProgramFiles\vatSys\bin\vatSys.exe",
        "${env:ProgramFiles(x86)}\vatSys\vatSys.exe",
        "$env:ProgramFiles\vatSys\vatSys.exe"
    )
    $VatsysExe = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $VatsysExe -or -not (Test-Path -LiteralPath $VatsysExe)) {
    throw 'Supply your installed executable, for example: .\Build.ps1 -VatsysExe "C:\Program Files (x86)\vatSys\bin\vatSys.exe"'
}
$vatsysDirectory = Split-Path -Parent (Resolve-Path -LiteralPath $VatsysExe).Path
if (-not (Test-Path -LiteralPath (Join-Path $vatsysDirectory 'RossCarlson.Vatsim.Network.dll'))) {
    throw 'The selected folder does not contain the vatSys network library.'
}
dotnet build (Join-Path $PSScriptRoot 'Plugin\ControllerLogoff.csproj') -c Release "-p:VatsysDir=$vatsysDirectory"
if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed.' }
dotnet run --project (Join-Path $PSScriptRoot 'Checks\Checks.csproj') -c Release "-p:VatsysDir=$vatsysDirectory"
if ($LASTEXITCODE -ne 0) { throw 'Offline checks failed.' }
dotnet run --project (Join-Path $PSScriptRoot 'LayoutChecks\LayoutChecks.csproj') -c Release "-p:VatsysDir=$vatsysDirectory" -- "$vatsysDirectory"
if ($LASTEXITCODE -ne 0) { throw 'Connection layout checks failed.' }
dotnet build (Join-Path $PSScriptRoot 'Installer\InstallControllerLogoff.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
Write-Host 'Built plugin, passed offline checks, and built installer.'
