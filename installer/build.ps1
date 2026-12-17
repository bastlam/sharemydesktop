<#
.SYNOPSIS
    Construit le MSI de ShareMyDesktop : filtre caméra (MSBuild), application publiée en
    autonome (dotnet publish), signature facultative des binaires, MSI (WiX v5), signature du MSI.

.EXAMPLE
    installer\build.ps1
    installer\build.ps1 -CertificateThumbprint 0123456789ABCDEF0123456789ABCDEF01234567
    installer\build.ps1 -PfxPath C:\certs\code.pfx -PfxPassword (Read-Host -AsSecureString)

.NOTES
    Sans certificat, les fichiers ne sont pas signés (un avertissement le rappelle).
    Résultat : artifacts\installer\ShareMyDesktop-<version>-x64.msi
#>
[CmdletBinding()]
param(
    # Empreinte SHA-1 d'un certificat de signature de code du magasin de l'utilisateur ou de la machine.
    [string]$CertificateThumbprint,
    # Ou fichier PFX et son mot de passe.
    [string]$PfxPath,
    [securestring]$PfxPassword,
    # Serveur d'horodatage RFC 3161 (la signature reste valide après l'expiration du certificat).
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    # Ne pas recompiler la solution (sorties déjà à jour).
    [switch]$SkipSolutionBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$publishDir = Join-Path $artifacts 'publish\app'
$cameraDir = Join-Path $artifacts 'publish\camera'

function Invoke-Checked([string]$what, [scriptblock]$command) {
    Write-Host "==> $what" -ForegroundColor Cyan
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $path = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($path) { return $path }
    }
    $command = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    throw 'MSBuild (Visual Studio with the C++ workload) not found.'
}

function Find-SignTool {
    $command = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $found = Get-ChildItem $kits -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1
    if ($found) { return $found.FullName }
    throw 'signtool.exe (Windows SDK) not found.'
}

$sign = [bool]$CertificateThumbprint -or [bool]$PfxPath
function Invoke-Sign([string[]]$files) {
    if (-not $sign) { return }
    $signtool = Find-SignTool
    $arguments = @('sign', '/fd', 'SHA256', '/tr', $TimestampUrl, '/td', 'SHA256')
    if ($CertificateThumbprint) {
        $arguments += @('/sha1', $CertificateThumbprint)
    } else {
        $arguments += @('/f', $PfxPath)
        if ($PfxPassword) {
            $plain = [System.Net.NetworkCredential]::new('', $PfxPassword).Password
            $arguments += @('/p', $plain)
        }
    }
    Invoke-Checked "Sign $($files.Count) file(s)" { & $signtool @arguments @files }
}

Push-Location $root
try {
    if (-not $sign) {
        Write-Warning 'No certificate given: binaries and MSI will NOT be signed (SmartScreen will warn users).'
    }

    # 1. Solution : filtre caméra C++ et projets C# (Release x64).
    if (-not $SkipSolutionBuild) {
        $msbuild = Find-MSBuild
        Invoke-Checked 'Build solution (Release x64)' {
            & $msbuild ShareMyDesktop.sln -restore -p:Configuration=Release -p:Platform=x64 -m -v:m -nologo
        }
    }

    # 2. Application autonome (runtime .NET inclus), dans un dossier propre.
    if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
    Invoke-Checked 'Publish application (self-contained win-x64)' {
        dotnet publish src\ShareMyDesktop.App -c Release -o $publishDir -nologo -v q
    }

    # 3. Copie du filtre (la copie est signée, pas la sortie de build).
    New-Item -ItemType Directory -Force $cameraDir | Out-Null
    $cameraDll = Join-Path $cameraDir 'ShareMyDesktop.Camera.dll'
    Copy-Item (Join-Path $root 'x64\Release\ShareMyDesktop.Camera.dll') $cameraDll -Force

    # 4. Signature des binaires de ShareMyDesktop (pas ceux du runtime .NET, déjà signés par Microsoft).
    Invoke-Sign @(
        (Join-Path $publishDir 'ShareMyDesktop.exe'),
        (Join-Path $publishDir 'ShareMyDesktop.dll'),
        (Join-Path $publishDir 'ShareMyDesktop.Core.dll'),
        $cameraDll)

    # 5. MSI.
    Invoke-Checked 'Build MSI (WiX v5)' {
        dotnet build installer\ShareMyDesktop.Installer.wixproj -c Release -nologo -v m "-p:AppPublishDir=$publishDir" "-p:CameraDll=$cameraDll"
    }
    $msi = Get-ChildItem (Join-Path $artifacts 'installer') -Filter 'ShareMyDesktop-*-x64.msi' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1

    # 6. Signature du MSI.
    Invoke-Sign @($msi.FullName)

    Write-Host "MSI ready: $($msi.FullName) ($([math]::Round($msi.Length / 1MB, 1)) MB)" -ForegroundColor Green
}
finally {
    Pop-Location
}
