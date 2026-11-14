# Fase 10 – App Flutter base: login y navegación por roles (informe técnico)

**Fecha:** 14-nov-2026 · **Estado:** completada · **Especificación:** [docs/mobile/fase-10-especificacion.md](../mobile/fase-10-especificacion.md) · **QA:** [fase-10-resultados](../qa/fase-10-resultados.md) · **App:** [mobile/README.md](../../mobile/README.md)

## Funcionalidades
- **Proyecto:** Flutter Android en `mobile/` (`com.aulacheck.aulacheck`), con Riverpod, Dio, go_router, flutter_secure_storage e intl.
- **Pantallas y sesión:**
  - **Splash:** valida la sesión guardada (`/api/auth/me`). Ante un error de red o 5xx ofrece reintentar sin borrar el token.
  - **Login:** validaciones, mostrar u ocultar la contraseña, y mensajes para 401, 429 (con cuenta regresiva), 400 y error de red.
  - **Token:** se guarda solo en el almacenamiento seguro; el interceptor agrega `Authorization`; un **401 global** cierra la sesión con aviso.
- **Navegación por rol** (go_router): redirige al inicio propio y cierra la sesión si el rol es desconocido.
- **Inicios con datos reales de la API:**
  - **Docente:** sus asignaturas y matriculados.
  - **Estudiante:** % de asistencia por asignatura, conteos por estado con ícono, indicador "En riesgo" y "Aún no hay sesiones procesadas"; también sus matrículas.
  - **Administrador:** conteos de asignaturas, estudiantes y usuarios, y la última sincronización de Canvas (solo lectura; P-17).
- **Perfil:** datos de `/me`, "Cerrar sesión" y "Cerrar todas las sesiones" con confirmación.
- **Distintivo "Datos simulados (Canvas y Zoom)"** en los inicios y el perfil.
- **Diseño:**
  - Material 3 índigo, con tema claro y oscuro automáticos;
  - estados de carga, vacío y error con "Reintentar";
  - accesibilidad: `Semantics`, objetivos de 48 dp y escala de texto hasta 2,0 sin desbordes;
  - fechas en hora local.
- **Seguridad de Android:** el tráfico sin cifrar se permite solo en debug y solo hacia `10.0.2.2` y `localhost`; release exige HTTPS. Nunca se registran el token ni la contraseña.

## Entorno y emulador
- **Imagen de sistema:** se instaló **`system-images;android-36;google_apis;x86_64`** con `sdkmanager`, que es lo que faltaba (autorizado). Se verificó antes lo instalado: había imágenes de API 35 y 37.2.
- **Instalación automática de Gradle:** en la primera compilación, el plugin de Android para Gradle instaló **Android SDK Platform 35** y **CMake 3.22.1**. Fue solo una adición (autorizado como "dependencias de Gradle/SDK") y queda registrado para la revisión del usuario.
- **AVD exclusivo `AulaCheck_API36`** en `C:\Proyectos\AulaCheck\.android-avd\`, con `ANDROID_AVD_HOME` fijado solo para el proceso:
  - puerto **5556**;
  - zona horaria `America/Tegucigalpa`;
  - se gestiona con `scripts\emulador.ps1`.
  - El AVD `Pixel_8_Pro` del usuario **no cambió** (mismas fechas).
- **Hook del proyecto actualizado:**
  - `sdkmanager` solo instala, nunca `--uninstall` ni `--update`;
  - `avdmanager create` solo para `AulaCheck*` y sin `--force`; `delete` y `move` siguen bloqueados;
  - `flutter run`/`install` y `adb install`/`emu kill` solo contra `emulator-5556`;
  - `adb kill-server` sigue bloqueado.
  - Se comprobó con 16 casos.
- **adb:** el servidor no estaba en ejecución y lo inició el primer `adb devices`. No se detuvo ni se reinició.

## Pruebas
- **Flutter:** **227/227** (`flutter test`) y `flutter analyze` sin avisos. Cubren:
  - splash en sus caminos;
  - login (validaciones, 401, 429, 400, red y éxito por rol);
  - la tabla completa de redirecciones (8 estados × 16 rutas);
  - el 401 global;
  - perfil, logout y logout-all;
  - los inicios con sus estados;
  - el distintivo;
  - que no haya token ni contraseña en los logs;
  - tema oscuro y escalas de texto 1,5 y 2,0 en 320×640 sin desbordes.
- **Regresión del backend:** **2060/2060**. El backend no cambió.
- **En el emulador exclusivo con la API real:**
  - login de **Docente** (2 asignaturas y 19 matriculados, que coinciden con la base), **Estudiante** y **Administrador** (4 asignaturas, 15 estudiantes, 11 usuarios y la última sincronización `Exitosa`);
  - pestañas y perfil;
  - cierre de sesión;
  - la zona horaria de Honduras verificada en el dispositivo.

## Defectos
| Id | Descripción | Estado |
|---|---|---|
| F10-01, F10-02 (baja) | Desbordes de texto con escala 1,5 en la tarjeta del Docente y en los conteos del Estudiante | Corregidos (widget `IconoTexto`); verificados también con escala 2,0 |
| O10-1 | "Asistencia: 0 %" con 0 sesiones procesadas, que parecía un 0 % real | Corregido: "Aún no hay sesiones procesadas" |
| Hora en el emulador | El "Último acceso" se veía en UTC porque el emulador estaba en UTC | El emulador exclusivo arranca con `America/Tegucigalpa` |

## Integridad y aislamiento
- **AulaCheckDB:** la huella es idéntica a la del inicio de la fase.
  - Los 2 cierres de sesión de la prueba en el emulador dejaron 2 filas en `TokensRevocados` (Id 2266 y 2267). Las detectó la regresión y se eliminaron, solo esas 2, en una transacción verificada.
- **PRUEBAS:** sin cambios. **SQL Server:** sin cambios.
- **Estado global:** las 13 comprobaciones sin cambios (Flutter, PATH, Git, certificados, proyectos y emulador 5554).
- **Otros proyectos Flutter y API Prueba:** sin cambios.
- No quedan en ejecución la API, el emulador exclusivo ni procesos de AulaCheck.
- **Incidencia:** en dos intentos de escribir por `adb input` en el emulador, el texto cayó en el campo equivocado porque el teclado tardó en abrirse, y la contraseña **demo** (documentada en el seed) quedó visible en capturas locales de `.tools`. Esas capturas se borraron y se borraron los datos de la app.

## Pendientes nuevos
- **P-17:** gestión administrativa completa en la app.
- **P-18:** revisar los paquetes que Gradle instaló en el Android SDK (Platform 35, CMake 3.22.1) y la imagen API 36 (unos 4,3 GB en disco).
- **P-19:** pruebas de integración automatizadas en el emulador (`integration_test`) en lugar de `adb input`.
