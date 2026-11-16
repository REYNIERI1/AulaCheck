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

---

# Fase 11 – Docente: asignaturas, sesiones, simulador, asistencia y dashboard

Especificación: `docs/mobile/fase-11-especificacion.md`. El Administrador reutiliza las mismas pantallas
sobre todas las asignaturas. Zoom es **simulado** (ZoomSimulator): la sección de la reunión muestra
siempre el distintivo "Datos simulados (Canvas y Zoom)".

## Estructura nueva
```text
lib/
  core/config/textos_docente.dart   Textos de la fase (clase TD)
  core/network/api_base.dart        Base de repositorios (errores -> ErrorApp)
  core/network/codigos_error.dart   Mapeo de `codigo` (ProblemDetails) a mensajes en español
  features/sesiones/    asignaturas (Administrador), detalle de asignatura (pestañas), lista y
                        formularios de sesiones, detalle de sesión, auditoría y parámetros
  features/zoom/        reunión simulada, escenarios, aleatorio, participaciones, vincular, línea de tiempo
  features/asistencia/  vista previa, procesar, lista, ajuste manual, historial y recalcular
  features/dashboard/   reporte de la asignatura con fl_chart (barras y dona)
  shared/widgets/acciones.dart      confirmar, avisar, BotonAccion, DatoEtiquetado, BotonVolver
```
Dependencia nueva: `fl_chart ^1.3.1`.

## Rutas nuevas
| Ruta | Pantalla |
|---|---|
| `/docente/asignaturas/:asignaturaId` · `/admin/asignaturas/:asignaturaId` | Detalle de asignatura (Sesiones · Dashboard · Parámetros) |
| `/admin/asignaturas` | Todas las asignaturas (se abre desde `tarjeta_asignaturas` del inicio) |
| `/docente/sesiones/:sesionId` · `/admin/sesiones/:sesionId` | Detalle de sesión |
| `…/sesiones/:sesionId/asistencia` | Vista previa (Finalizada) o asistencia (Procesada) |

El Estudiante no accede: la redirección por rol de la Fase 10 lo devuelve a `/estudiante`.
Los formularios (nueva sesión, edición y recurrentes) son páginas de pantalla completa sin ruta propia.

## Errores por `codigo`
`mapearDioError` devuelve `ErrorReglaNegocio` con `codigo`, `detalle`, `estadoActual` y `disponibleDesdeUtc`.
El mensaje sale de `mensajePorCodigo` (`core/network/codigos_error.dart`); si el código no tiene mapeo, se
muestra el `detail` del servidor. `CONFLICTO_HORARIO` muestra el `detail`; `TRANSICION_NO_PERMITIDA` y
`SESION_NO_EDITABLE` agregan "Estado actual: …"; `MARGEN_EVENTOS_PENDIENTE` agrega "Disponible desde: <hora local>".

## Puntos de inyección nuevos
`sesionesRepositoryProvider`, `zoomRepositoryProvider`, `asistenciaRepositoryProvider` y
`dashboardRepositoryProvider` (todos sobre `dioProvider`, así que el adaptador falso de la Fase 10 sirve).

## Notas para las pruebas
- Fecha y hora se pueden **escribir** (`dd/MM/aaaa` y `HH:mm`); el ícono abre el selector nativo.
- Los avisos de éxito son `SnackBar` (4 s) y pueden tapar un botón inferior: avance el reloj
  (`pump(const Duration(seconds: 5))`) antes de tocar. Al abrir un formulario o una confirmación se quitan solos.
- Participaciones, No identificados, Línea de tiempo y Auditoría son `ExpansionTile`: se cargan al expandirlos.
- Errores de transición, de procesar y de recalcular: diálogo `dialogo_error`. Errores del simulador y de vincular: `SnackBar`.

## Keys de la Fase 11
| Key | Widget |
|---|---|
| `asignaturas_admin`, `asignatura_<id>` | Lista del Administrador y sus tarjetas (la tarjeta del Docente ahora también abre el detalle) |
| `detalle_asignatura`, `tab_sesiones`, `tab_dashboard`, `tab_parametros`, `boton_volver` | Detalle de asignatura |
| `lista_sesiones`, `sesion_<id>`, `sesiones_conteo`, `cargar_mas` | Lista paginada |
| `filtro_todas`, `filtro_<Estado>` (`Programada`, `EnCurso`, `Finalizada`, `Procesada`, `Cancelada`) | Chips de filtro |
| `fab_nueva_sesion`, `boton_recurrentes` | Crear sesión / recurrentes |
| `formulario_sesion`, `sesion_titulo`, `sesion_fecha`, `sesion_hora`, `sesion_duracion`, `sesion_tolerancia`, `sesion_porcentaje`, `sesion_guardar` | Formulario de sesión (crear y editar) |
| `formulario_recurrentes`, `rec_titulo`, `rec_fecha_inicio`, `rec_fecha_fin`, `rec_dia_<Dia>` (`Lunes`…`Domingo`, sin tilde), `rec_hora`, `rec_nota_zona`, `rec_duracion`, `rec_tolerancia`, `rec_porcentaje`, `rec_guardar` | Formulario de recurrentes |
| `formulario_error` | Error general de un formulario |
| `detalle_sesion`, `sesion_datos`, `sesion_estado`, `sesion_parametros_origen` | Detalle de sesión |
| `accion_iniciar`, `accion_editar`, `accion_cancelar`, `accion_finalizar`, `accion_vista_previa`, `accion_procesar`, `accion_ver_asistencia`, `accion_recalcular`, `sin_acciones` | Acciones según el estado |
| `dialogo_confirmacion`, `confirmacion_aceptar`, `confirmacion_cancelar` | Confirmación genérica (iniciar, finalizar, procesar, recalcular, sesión corta) |
| `dialogo_cancelar`, `cancelar_motivo`, `cancelar_confirmar`, `cancelar_descartar` | Cancelar sesión |
| `dialogo_error`, `dialogo_error_mensaje`, `dialogo_error_cerrar` | Error de una acción |
| `seccion_auditoria`, `auditoria_<id>` | Auditoría |
| `seccion_reunion`, `reunion_sin`, `reunion_crear`, `reunion_datos`, `simulador_escenario`, `simulador_aleatorio`, `simulador_no_disponible` | Reunión y simulador |
| `dialogo_escenarios`, `escenario_<nombre>` | Lista de escenarios |
| `dialogo_aleatorio`, `aleatorio_semilla`, `aleatorio_participantes`, `aleatorio_no_identificados`, `aleatorio_reconexiones`, `aleatorio_generar` | Generador aleatorio |
| `resultado_ingesta`, `resultado_cerrar` | Resultado de la simulación |
| `seccion_participaciones`, `participacion_<estudianteId>` | Participaciones |
| `seccion_no_identificados`, `no_identificado_<idParticipante>`, `vincular_<idParticipante>`, `dialogo_vincular`, `vincular_estudiante_<estudianteId>` | No identificados y vinculación |
| `seccion_linea_tiempo`, `evento_<id>` | Línea de tiempo |
| `asistencia`, `vista_previa`, `advertencia_margen`, `asistencia_procesar`, `asistencia_procesada`, `asistencia_recalcular`, `asistencia_no_disponible`, `asistencia_sin_filas` | Pantalla de asistencia |
| `asistencia_resumen`, `asistencia_<estudianteId>`, `asistencia_estado_<id>`, `ajuste_manual_<id>`, `explicacion_<id>`, `ajustar_<id>`, `historial_<id>` | Resumen y filas |
| `dialogo_ajuste`, `ajuste_estado_<Estado>` (`Presente`, `Tarde`, `Ausente`, `Justificado`), `ajuste_motivo`, `ajuste_error`, `ajuste_guardar`, `ajuste_cancelar` | Ajuste manual |
| `dialogo_historial`, `ajuste_<id>`, `historial_cerrar` | Historial de ajustes |
| `resultado_recalculo` | Resultado del recálculo |
| `dashboard`, `dash_sesiones`, `dash_asistencia`, `dash_riesgo`, `dash_barras`, `dash_dona`, `dash_leyenda`, `riesgo_<estudianteId>`, `dash_sin_riesgo` | Dashboard (vacío: `estado_vacio` dentro de `dashboard`) |
| `parametros`, `parametros_tolerancia`, `parametros_porcentaje`, `parametros_guardar` | Parámetros (Administrador) |
| `parametros_tolerancia_valor`, `parametros_porcentaje_valor`, `parametros_solo_lectura` | Parámetros (Docente, solo lectura) |
| `cargando_<seccion>`, `error_<seccion>`, `vacio_<seccion>` | Estados de las secciones incrustadas (`reunion`, `participaciones`, `no_identificados`, `linea_tiempo`, `auditoria`, `escenarios`, `matriculados`, `vista_previa`, `asistencia`, `ajustes`) |

---

# Fase 12 – Reportes y perfil del estudiante

Especificación: `docs/mobile/fase-12-especificacion.md`. Solo lectura sobre los endpoints de las fases 8 y 9.

## Estructura nueva
```text
lib/features/reportes/
  domain/modelos_reportes.dart      RegistroAsistencia, IndicadoresEstudiante, ReporteDetallado, HistorialEstudiante, RangoFechas
  data/reportes_repository.dart     me/asistencias, reporte de asignatura, historial y rutas de los 3 CSV
  data/exportador_csv.dart          ExportadorCsv (interfaz), ExportadorCsvApi, SalidaArchivos (guardar + compartir)
  presentation/mi_asistencia.dart   Pestaña "Asistencia" y detalle por asignatura (Estudiante)
  presentation/reportes_tab.dart    Pestaña "Reportes" del detalle de asignatura
  presentation/historial_estudiante_screen.dart
  presentation/widgets_reportes.dart  TarjetaRegistro, BloqueIndicadores, BotonExportarCsv
lib/features/inicio/presentation/perfil_estudiante.dart   Perfil ampliado (resumen global y matrículas)
```
Dependencias nuevas: `path_provider ^2.1.6` y `share_plus ^13.3.1`.

## Rutas nuevas
| Ruta | Pantalla |
|---|---|
| `/estudiante/asistencia` | Pestaña "Asistencia" (barra del Estudiante: Inicio · Asistencia · Asignaturas · Perfil) |
| `/estudiante/asignatura/:asignaturaId` | Detalle de asistencia de una asignatura (se abre desde `resumen_<id>`) |
| `/docente/asignaturas/:asignaturaId/estudiantes/:estudianteId` · `/admin/…` | Historial del estudiante |

La pestaña "Reportes" es la tercera del detalle de asignatura (Sesiones · Dashboard · Reportes · Parámetros).
La redirección por rol no cambia: el Estudiante no entra a `/docente` ni `/admin`, y viceversa.

## Exportación CSV
- `ExportadorCsv.exportar(path, query:, nombrePorDefecto:)` descarga los bytes con Dio (`ResponseType.bytes`),
  toma el nombre de `Content-Disposition` (saneado), guarda en `<temporal>/exportaciones/` y abre la hoja de compartir.
- **Inyección para pruebas:** `exportadorCsvProvider` (sustituye todo) o `salidaArchivosProvider`
  (`SalidaArchivos`: solo guardar y compartir; conserva la descarga real con el adaptador HTTP falso, útil para
  probar `LIMITE_EXPORTACION` y los errores de red).
- El contenido del CSV nunca se muestra ni se registra. `ArchivoExportado` solo lleva nombre y ruta.
- Éxito: `SnackBar` "Archivo listo: <nombre>". Error: diálogo `dialogo_error`.
- Rango del reporte: fechas locales `dd/MM/aaaa`, ambos extremos incluidos; se envían `desde` (00:00 local) y
  `hasta` (00:00 del día siguiente) en UTC con `Z`.

## Keys de la Fase 12
| Key | Widget |
|---|---|
| `nav_asistencia` | Destino nuevo de la barra del Estudiante (`nav_seccion` sigue siendo "Asignaturas") |
| `mi_asistencia`, `filtro_asignatura_todas`, `filtro_asignatura_<asignaturaId>` | Pestaña "Asistencia" y su filtro |
| `detalle_mi_asistencia`, `detalle_mi_asistencia_lista`, `detalle_indicadores`, `asignatura_no_encontrada` | Detalle por asignatura (Estudiante) |
| `registro_<sesionId>`, `registro_estado_<sesionId>`, `registro_ajuste_<sesionId>`, `registro_explicacion_<sesionId>` | Registro de asistencia (Estudiante e historial) |
| `registros_conteo`, `registros_cargar_mas` | Paginación de registros (vacío: `estado_vacio` dentro de la lista) |
| `perfil_estudiante`, `perfil_global`, `perfil_global_sesiones`, `perfil_global_porcentaje`, `perfil_matricula_<asignaturaId>` | Perfil ampliado del Estudiante |
| `tab_reportes`, `reportes` | Pestaña "Reportes" |
| `reporte_desde`, `reporte_hasta`, `reporte_aplicar`, `reporte_limpiar`, `reporte_error_rango`, `reporte_error_servidor` | Filtro de rango (validación local y 400 del servidor) |
| `reporte_totales`, `reporte_solo_riesgo`, `reporte_sin_riesgo`, `reporte_exportar` | Totales, "Solo en riesgo" y exportación |
| `reporte_tarjetas`, `reporte_tarjeta_<estudianteId>`, `reporte_estudiante_<estudianteId>` | Tarjetas (ancho < 560 dp); `reporte_estudiante_<id>` es el encabezado que abre el historial |
| `reporte_tabla`, `reporte_estudiante_<estudianteId>` | Tabla (ancho ≥ 560 dp); la celda de la cuenta lleva la Key y la fila abre el historial |
| `historial_estudiante`, `historial_lista`, `historial_indicadores`, `historial_exportar`, `historial_sin_registros`, `historial_vacio` | Historial del estudiante (404 → `historial_sin_registros`) |
| `asistencia_exportar` | CSV de la sesión en la pantalla de asistencia (solo `Procesada`) |
