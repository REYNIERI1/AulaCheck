# AulaCheck – App móvil (Flutter, Android)

App de la Fase 10: login, sesión segura y navegación por rol (Administrador, Docente y Estudiante).
Consume **solo** la API de AulaCheck. Canvas y Zoom son **simuladores** del backend; la app muestra el
distintivo "Datos simulados (Canvas y Zoom)" y nunca afirma que exista una integración real.

Especificación: `docs/mobile/fase-10-especificacion.md` · Contrato: `docs/contrato-api.md` ·
Guía de sesión: `docs/integracion/flutter-autenticacion.md`.

## Requisitos
- Flutter 3.47.5 (Dart 3.13.4), Android SDK 36.
- La API en `http://localhost:5250` (`scripts\run-api.ps1`).

## Comandos (desde `mobile/`)
```text
flutter pub get
flutter analyze
flutter test
flutter build apk --debug --dart-define=API_BASE_URL=http://10.0.2.2:5250
```

**Ejecución en el emulador:** solo en el AVD exclusivo de AulaCheck y con autorización
(ver `CLAUDE.md`, regla 12). Nunca en el emulador que el usuario tiene abierto.
```text
flutter run -d <id-del-AVD-de-AulaCheck> --dart-define=API_BASE_URL=http://10.0.2.2:5250
```

## URL de la API
- Se inyecta con `--dart-define=API_BASE_URL=...` (`lib/core/config/entorno.dart`).
- Por defecto: `http://10.0.2.2:5250` (alias del `localhost` de la PC dentro del emulador).
- En release la app exige `https://` (falla al arrancar si no).
- HTTP sin cifrar se permite **solo en debug** y **solo** hacia `10.0.2.2` y `localhost`
  (`android/app/src/debug/res/xml/network_security_config.xml`, referenciado desde
  `android/app/src/debug/AndroidManifest.xml`). El manifiesto `main` no usa `usesCleartextTraffic`.

## Estructura
```text
lib/
  main.dart, app.dart
  core/config/    Entorno (API_BASE_URL) y Textos (todos los textos de la UI)
  core/network/   Dio (api_cliente), AuthInterceptor, ErrorApp y mapeo de errores
  core/storage/   AlmacenSeguro (flutter_secure_storage) y SesionSegura
  core/router/    go_router con redirect por sesión y rol (rutas.dart: función pura redirigirPorSesion)
  core/theme/     Material 3 índigo claro/oscuro; EstadoAsistencia (colores + íconos)
  core/time/      Reloj inyectable y formato de fechas (hora local, es)
  features/auth/  data (AuthRepository), domain (modelos), presentation (SesionController, splash, login)
  features/inicio/ data, domain, presentation (inicios por rol, Canvas, asignaturas, perfil)
  shared/widgets/ DistintivoSimulado, EstadoCargando, EstadoVacio, EstadoError, TarjetaInfo, ListaAsync
```

## Rutas
| Ruta | Rol |
|---|---|
| `/splash` | Mientras se verifica la sesión (o error con "Reintentar") |
| `/login` | Sin sesión |
| `/admin`, `/admin/canvas`, `/admin/perfil` | Administrador |
| `/docente`, `/docente/asignaturas`, `/docente/perfil` | Docente |
| `/estudiante`, `/estudiante/asignaturas`, `/estudiante/perfil` | Estudiante |

## Puntos de inyección para pruebas (Riverpod)
| Provider | Uso en pruebas |
|---|---|
| `almacenSeguroProvider` | `overrideWithValue(AlmacenEnMemoria({...}))` (claves en `SesionSegura.kToken`, `kExpiraEn`, `kUsuario`) |
| `httpClientAdapterProvider` | Adaptador HTTP falso; conserva el `AuthInterceptor` |
| `dioProvider` | Sustituir el `Dio` completo (sin interceptor de sesión) |
| `relojProvider` | Reloj fijo o desfasado (`Reloj.ahoraUtc()`) |
| `entornoProvider` | Otra URL base |
| `authRepositoryProvider`, `inicioRepositoryProvider` | Repositorios falsos |

`AulaCheckApp(themeMode: ThemeMode.dark)` fuerza el tema. Los providers de datos no reintentan solos.

## Keys estables
| Key | Widget |
|---|---|
| `splash`, `splash_error` | Pantalla splash y su estado de error |
| `login` | Pantalla de login |
| `login_email`, `login_password` | Campos del login |
| `login_toggle_password` | Mostrar u ocultar la contraseña |
| `login_submit` | Botón "Entrar" |
| `login_progreso` | Indicador dentro del botón mientras envía |
| `login_error` | Mensaje de error del login (incluye la cuenta regresiva del 429) |
| `login_aviso_sesion` | Aviso de sesión finalizada/expirada/cerrada en todos los dispositivos |
| `distintivo_simulado` | Chip "Datos simulados (Canvas y Zoom)" |
| `estado_cargando`, `estado_vacio`, `estado_error`, `boton_reintentar` | Estados compartidos |
| `barra_navegacion`, `nav_inicio`, `nav_seccion`, `nav_perfil` | Barra inferior |
| `inicio_administrador`, `inicio_docente`, `inicio_estudiante` | Listas de inicio |
| `tarjeta_asignaturas`, `tarjeta_estudiantes`, `tarjeta_usuarios`, `tarjeta_canvas` | Inicio del Administrador |
| `canvas_admin`, `sincronizacion_detalle` | Sección Canvas (solo lectura) |
| `tarjeta_mis_asignaturas` | Resumen en el inicio del Docente |
| `mis_asignaturas_docente`, `asignatura_<id>` | Lista del Docente y sus tarjetas |
| `resumen_<asignaturaId>`, `en_riesgo_<asignaturaId>` | "Mi asistencia" del Estudiante |
| `mis_matriculas_estudiante`, `matricula_<asignaturaId>` | "Mis asignaturas" del Estudiante |
| `perfil`, `perfil_nombre`, `perfil_correo`, `perfil_rol` | Perfil |
| `perfil_codigo_empleado`, `perfil_departamento`, `perfil_numero_cuenta`, `perfil_ultimo_acceso` | Perfil (si aplican) |
| `perfil_cerrar_sesion`, `perfil_cerrar_todas` | Botones de cierre |
| `dialogo_cerrar_todas`, `dialogo_cancelar`, `dialogo_confirmar` | Confirmación de "Cerrar todas las sesiones" |

## Seguridad
- El token y el usuario mínimo (id, correo, nombre, rol) y la expiración efectiva se guardan solo en
  `flutter_secure_storage`. No hay `SharedPreferences`.
- No hay interceptor de logs: nunca se registran la contraseña, el token ni la cabecera `Authorization`.
- Solo un 401 fuera del login (o la expiración local) cierra la sesión. 5xx y errores de red la conservan.
