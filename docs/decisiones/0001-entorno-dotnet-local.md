# ADR 0001 – SDK .NET 10 local al proyecto

**Fecha:** 10-nov-2026 · **Estado:** aceptada

## Contexto
El equipo tiene .NET SDK 8.0.426 instalado globalmente, y lo usan otros proyectos académicos (`Prueba`) que deben quedar intactos. .NET 8 termina su soporte el 10-nov-2026. El instalador oficial de .NET 10 cambiaría el SDK por defecto de todo el sistema.

## Decisión
Instalar el SDK 10.0.404 con el script oficial firmado `dotnet-install.ps1` en `C:\Proyectos\AulaCheck\.dotnet`, con `-NoPath`. Se usa siempre mediante `scripts\dotnet.ps1`, que fija las variables de entorno solo para su proceso y aísla `DOTNET_CLI_HOME` y las cachés de NuGet dentro del proyecto. `backend\global.json` fija la versión.

## Incidente durante la instalación
La primera ejecución del SDK local (antes de agregar las variables de exclusión al script) provocó dos cambios fuera del proyecto:
1. Agregó `C:\Proyectos\AulaCheck\.dotnet-home\.dotnet\tools` al PATH de **usuario**.
2. Creó un nuevo certificado "ASP.NET Core HTTPS development certificate" (no confiable) en `Cert:\CurrentUser\My`, con huella `86B6CB83CC998EE486FE355B0BEAFE46210E76C7`. El certificado previo del usuario (`C07597E1…`, del 17-oct-2026) no se tocó.

Medidas tomadas:
- `scripts\dotnet.ps1` ahora fija `DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false` y `DOTNET_GENERATE_ASPNET_CERTIFICATE=false`.
- **Reversión ejecutada con autorización del usuario (10-nov-2026):**
  - Se quitó solo la entrada `C:\Proyectos\AulaCheck\.dotnet-home\.dotnet\tools` del PATH de usuario, conservando el tipo `ExpandString`. El respaldo está en `.tools\backup-path-usuario-antes-reversion.txt` (no versionado).
  - Se eliminó solo el certificado `86B6CB83CC998EE486FE355B0BEAFE46210E76C7`, junto con su clave privada.
  - El certificado previo `C07597E10EBBA8C648E09737CBE5E89135B8D084` sigue intacto.
  - Al volver a ejecutar el SDK local, no se recrearon ni el certificado ni la entrada del PATH.

## Consecuencias
- El `dotnet` del sistema sigue en 8.0.426 y los proyectos ajenos no cambian.
- VS Code usa el SDK local solo en este espacio de trabajo (`.vscode/settings.json`).
- Ocupa unos 775 MB dentro del proyecto (no versionados).
