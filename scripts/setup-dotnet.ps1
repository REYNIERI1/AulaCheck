# Instala el SDK de .NET 10 SOLO dentro de C:\Proyectos\AulaCheck\.dotnet
# No usa permisos de administrador, no modifica el PATH, el registro ni la instalación global de .NET.
param([string]$Channel = '10.0')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$installer = Join-Path $root '.tools\installer\dotnet-install.ps1'
$installDir = Join-Path $root '.dotnet'

if (-not (Test-Path $installer)) {
    New-Item -ItemType Directory -Force -Path (Split-Path $installer) | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer -UseBasicParsing
}

$sig = Get-AuthenticodeSignature $installer
if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notlike '*O=Microsoft Corporation*') {
    throw "Firma inválida de dotnet-install.ps1 ($($sig.Status)). Instalación cancelada."
}

& $installer -Channel $Channel -InstallDir $installDir -NoPath
