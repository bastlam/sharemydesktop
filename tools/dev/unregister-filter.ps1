# Désenregistre le filtre caméra ShareMyDesktop (développement, avant l'installateur).
# Demande l'élévation : l'enregistrement DirectShow est fait pour toute la machine.
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$dll = Join-Path $root "x64\$Configuration\ShareMyDesktop.Camera.dll"
if (-not (Test-Path $dll)) {
    throw "Filtre introuvable : $dll. Construisez d'abord la solution avec MSBuild (Platform=x64)."
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    # Relance élevée du même script avec les mêmes paramètres.
    Start-Process powershell.exe -Verb RunAs -Wait -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-Configuration', $Configuration)
    return
}

$process = Start-Process regsvr32.exe -ArgumentList "/u /s `"$dll`"" -Wait -PassThru
if ($process.ExitCode -ne 0) {
    throw "regsvr32 a échoué (code $($process.ExitCode))."
}
Write-Host "Désenregistré : $dll"
