# Fase 10 – App Flutter base: login y navegación por roles (especificación)

Propiedad del arquitecto. La implementa `flutter-dev` en `mobile/` y la prueba `qa-tester` en `mobile/test/`.
**Fuentes:** `docs/contrato-api.md` (fases 3, 4, 6, 8 y 9) y `docs/integracion/flutter-autenticacion.md`. El contrato no se cambia desde Flutter.

## Proyecto
- `flutter create --org com.aulacheck --project-name aulacheck --platforms android mobile` (solo Android).
- **Dependencias:** `flutter_riverpod`, `dio`, `go_router`, `flutter_secure_storage`, `intl`. `fl_chart` se agrega en la Fase 11, no ahora.
  - Fija versiones compatibles con el Flutter instalado (3.47.5) y sin dependencias globales.
- **Lints:** `flutter_lints`, con 0 avisos en `flutter analyze`.
- **Estructura:**
```
lib/
  main.dart, app.dart
  core/config/        (Entorno: URL base por --dart-define API_BASE_URL, por defecto http://10.0.2.2:5250)
  core/network/       (Dio, interceptor de token, mapeo de errores -> ErrorApp en español)
  core/storage/       (SesionSegura sobre flutter_secure_storage)
  core/router/        (go_router con redirect por sesión y rol)
  core/theme/         (Material 3, ColorScheme.fromSeed índigo, claro/oscuro automáticos)
  features/auth/      (datos, estado Riverpod, pantallas splash y login)
  features/inicio/    (InicioAdministrador, InicioDocente, InicioEstudiante, Perfil)
  shared/widgets/     (DistintivoSimulado, EstadoCargando, EstadoVacio, EstadoError, TarjetaInfo)
```

## Comportamiento
1. **Splash:**
   - lee el token seguro;
   - si no hay token o venció (`exp`) → login;
   - si hay token, `GET /api/auth/me`: 200 → inicio según el rol; 401 → borra el token y va al login con "Su sesión expiró. Inicie sesión de nuevo."; error de red o 5xx → pantalla de error con "Reintentar", **sin** borrar el token.
2. **Login:**
   - correo y contraseña, validados en el cliente (correo con formato válido, contraseña obligatoria);
   - mostrar u ocultar la contraseña;
   - el botón deshabilitado mientras envía, con un indicador de progreso;
   - **mensajes por código:**
     - 401: "Correo o contraseña incorrectos.";
     - 423 o el bloqueo que indique la guía: el mensaje del servidor;
     - 429: "Demasiados intentos. Espere un momento.";
     - 400: errores por campo;
     - error de red: "No se pudo conectar con el servidor.".
   - **Nunca** registrar la contraseña ni el token, ni siquiera en `debugPrint`.
3. **Sesión:**
   - el token y los datos mínimos del usuario (id, nombre, rol, `expiresAtUtc`) se guardan en `flutter_secure_storage`;
   - el interceptor agrega `Authorization: Bearer`;
   - **un 401 en cualquier endpoint** (salvo el login) → borra la sesión y lleva al login con el aviso.
4. **Navegación por rol** (go_router, `redirect`):
   - sin sesión → `/login`;
   - `Administrador` → `/admin`; `Docente` → `/docente`; `Estudiante` → `/estudiante`;
   - una ruta de otro rol → redirige al inicio propio;
   - un rol desconocido → cierra la sesión.
5. **Inicios por rol:**
   - **Barra inferior:** Inicio · (sección del rol) · Perfil.
   - **Contenido:** datos reales de la API, sin inventar nada:
     - **Docente:** "Mis asignaturas" (`GET /api/docentes/me/asignaturas`, ya existe), con tarjetas de código, nombre, sección, periodo y matriculados.
     - **Estudiante:** "Mi asistencia" (`GET /api/estudiantes/me/resumen-asistencia`), con una tarjeta por asignatura: % de asistencia, conteos, el indicador "en riesgo" y un estado vacío si no hay datos. También "Mis asignaturas" (`GET /api/estudiantes/me/matriculas`).
     - **Administrador:** tarjetas de navegación básica con conteos reales (asignaturas `GET /api/asignaturas?tamano=1` → `total`, estudiantes, usuarios), más un acceso a "Sincronización Canvas" que muestra la última ejecución (`GET /api/integraciones/canvas/sincronizaciones?tamano=1`). Es solo lectura; la gestión completa queda pendiente (P-17).
6. **Perfil:**
   - nombre, correo y rol (de `GET /api/auth/me`);
   - "Cerrar sesión" (`POST /api/auth/logout` y borrado local; si falla la red, se borra igual);
   - "Cerrar todas las sesiones" (`POST /api/auth/logout-all`, con confirmación).
7. **Distintivo "Datos simulados":** visible en las pantallas de inicio (un chip discreto con ícono) y en el perfil, con el texto "Datos simulados (Canvas y Zoom)". Nunca se afirma que hay una integración real.
8. **Estados:** "cargando" con un indicador o esqueleto; "vacío" con un mensaje útil; "error" con un mensaje en español y un botón "Reintentar". *Pull-to-refresh* en las listas.
9. **Fechas:** la API entrega UTC; se muestran en hora local con `intl` (`es`).

## Diseño
- **Base:** Material 3. Semilla índigo (`Color(0xFF3F51B5)` o similar), con tema claro y oscuro (`ThemeMode.system`).
- **Formas y espaciado:** tarjetas de 16 dp de radio; espaciado de 8 dp; tipografía del sistema con la escala de Material 3.
- **Colores de estado de asistencia** (helper reutilizable para las fases 11 y 12), siempre con ícono:
  - Presente: verde;
  - Tarde: ámbar;
  - Ausente: rojo;
  - Justificado: azul.
- **Accesibilidad:**
  - etiquetas `Semantics` en los íconos y botones;
  - objetivos de 48 dp;
  - contraste AA;
  - respetar el tamaño de texto del sistema sin desbordes (`textScaler` hasta 1,5).
- **Adaptable:** el contenido con ancho máximo de 600 dp, centrado en pantallas anchas.
- **Textos:** todo en español, centralizado en constantes. No hace falta i18n completa.

## Android
- `minSdk` lo define Flutter; `targetSdk` y `compileSdk` según el SDK instalado (36).
- **Tráfico sin cifrar:** `network_security_config.xml` lo permite **solo** hacia `10.0.2.2` y `localhost` (desarrollo), referenciado desde el manifiesto. No se habilita `usesCleartextTraffic` global.
- Permiso `INTERNET`.
- Nombre visible: "AulaCheck".

## Pruebas (qa-tester, en `mobile/test/`)
- **Pruebas de widgets** con Dio simulado (interceptor o adaptador falso) y almacenamiento seguro falso:
  - splash en sus 4 caminos;
  - login: validación y mensajes 401, 429, red y éxito por cada rol;
  - redirecciones por rol y entre roles;
  - el 401 global cierra la sesión;
  - perfil y logout;
  - el distintivo de datos simulados;
  - estados de carga, vacío y error;
  - tema oscuro sin errores;
  - escala de texto 1,5 sin desbordes.
- `flutter analyze` con 0 avisos.

## Fuera de alcance
- Las pantallas de gestión del docente (Fase 11).
- Reportes, CSV y el perfil ampliado del estudiante (Fase 12).
- La gestión administrativa completa (P-17).
- El refresh token (P-02).
