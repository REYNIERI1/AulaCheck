# AulaCheck – Sistema Inteligente de Gestión y Control de Asistencia Académica

Proyecto final de **Programación Móvil I**, Universidad Tecnológica de Honduras (UTH). Equipo **CYBERFORCE**.
Catedrático: Máster Kevin Alexander Maradiaga.

Integrantes: Reynieri Francisco Molina Ortiz · Oscar Servando López Sánchez · Carlos José Barahona Rivera.

AulaCheck calcula la asistencia de clases virtuales a partir de la conexión real de cada participante (entradas, salidas y reconexiones), con un porcentaje mínimo de permanencia y una tolerancia de tardanza.

## Estado de las integraciones
| Fuente | Estado |
|---|---|
| Canvas | **Simulado** (datos JSON propios). No hay integración real con Canvas. |
| Zoom | **Simulado** (escenarios y generador de eventos). No hay integración real con Zoom. |
| Jitsi (JaaS, 8x8) | **Integración real opcional**, en un entorno aparte. Requiere sus propias credenciales de JaaS ([docs/jitsi.md](docs/jitsi.md)). |

## Estructura
```text
mobile/       App Flutter (Android): pantallas, estado (Riverpod), cliente HTTP (Dio)
backend/      API ASP.NET Core (.NET 10) por capas, y sus pruebas
database/     Scripts SQL de las migraciones y verificación
simulators/   Datos de los simuladores de Canvas y Zoom
scripts/      Utilidades de PowerShell
docs/         Contrato de la API, modelo de datos, decisiones y QA
```

## Requisitos
- Windows 10/11 con PowerShell 5.1
- SQL Server local (instancia predeterminada, autenticación de Windows)
- Flutter 3.47.5 (Dart 3.13.4) y Android SDK 36
- .NET 10 SDK (el script `setup-dotnet.ps1` lo instala dentro de la carpeta del proyecto)
- Git

## Dependencias principales
- **App** (`mobile/pubspec.yaml`): flutter_riverpod, go_router, dio, flutter_secure_storage, local_auth, fl_chart, intl, url_launcher, path_provider, share_plus.
- **API** (`backend/src/*/*.csproj`): ASP.NET Core, Entity Framework Core (SQL Server), autenticación JWT. La herramienta `dotnet-ef` es local (`backend/dotnet-tools.json`).

## Instalación y ejecución
Todos los comandos se ejecutan desde la raíz del repositorio.

1. Instalar el SDK local de .NET 10:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\setup-dotnet.ps1
```
2. Generar la clave JWT de desarrollo (queda en un archivo local ignorado por Git):
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\new-jwt-key.ps1
```
3. (Recomendado) Definir su propia contraseña para los usuarios de demostración, de 12 caracteres o más, agregando `"Database": { "SeedPassword": "..." }` a `backend\src\AulaCheck.Api\appsettings.Development.local.json`. Si no se define, se usa el valor de ejemplo documentado en [database/seed/README.md](database/seed/README.md), solo apto para pruebas locales.

4. Crear la base `AulaCheckDB` con datos ficticios:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-update.ps1
```
5. Iniciar la API en `http://localhost:5250`:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1
```
6. En otra terminal, ejecutar la app en un emulador Android:
```powershell
cd mobile; flutter pub get; flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5250
```

Cuentas de demostración: `admin@demo.aulacheck.test`, `docente01@demo.aulacheck.test`, `estudiante01@demo.aulacheck.test`.

## Pruebas
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\dotnet.ps1 test backend\AulaCheck.sln
```
```powershell
cd mobile; flutter analyze; flutter test
```
Las pruebas de base de datos y de extremo a extremo requieren `AulaCheckDB` recién creada.

## Seguridad del repositorio
No se publican claves JWT, credenciales de JaaS o de túneles, ni archivos `*.local.json`. Los dominios de despliegue se sustituyeron por `example.com`. Todos los datos de demostración son ficticios.

Proyecto académico desarrollado con asistencia de herramientas de inteligencia artificial (Claude Code).
