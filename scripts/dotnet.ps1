# Ejecuta el SDK de .NET LOCAL de AulaCheck (C:\Proyectos\AulaCheck\.dotnet).
# Las variables de entorno se fijan solo para este proceso: no afectan al sistema ni a otros proyectos.
# Uso: powershell -NoProfile -File scripts\dotnet.ps1 <argumentos de dotnet>

$root = Split-Path -Parent $PSScriptRoot
$dotnetDir = Join-Path $root '.dotnet'
$dotnetExe = Join-Path $dotnetDir 'dotnet.exe'

if (-not (Test-Path $dotnetExe)) {
    Write-Error "No se encontró el SDK local. Ejecuta: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\setup-dotnet.ps1"
    exit 1
}

$env:DOTNET_ROOT = $dotnetDir
$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-home'      # herramientas y estado de primera ejecución
$env:NUGET_PACKAGES = Join-Path $root '.nuget\packages'    # caché de paquetes propia del proyecto
$env:NUGET_HTTP_CACHE_PATH = Join-Path $root '.nuget\http-cache'
# Evitan efectos globales de la "primera ejecución" del SDK:
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'             # no agregar carpetas al PATH de usuario
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'          # no crear certificados en el almacén del usuario
# Evitan procesos de compilación residentes (no quedan MSBuild/VBCSCompiler en segundo plano):
$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$env:UseSharedCompilation = 'false'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:PATH = "$dotnetDir;$env:PATH"

& $dotnetExe @args
exit $LASTEXITCODE
