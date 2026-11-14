# QA Fase 10 – App Flutter (pruebas de widgets)

Fecha: 2026-11-13 · Flutter 3.47.5 · `flutter test` sin dispositivo (no se usaron emuladores).
API falsa = adaptador Dio (`httpClientAdapterProvider`, conserva el `AuthInterceptor`), `AlmacenEnMemoria`,
`RelojFijo` y pantalla de teléfono 360x780 dp. Backend sin cambios: no hubo regresión de backend.

## Resultado
| Archivo (`mobile/test/`) | Pruebas | Fallidas |
|---|---|---|
| `splash_test.dart` | 11 | 0 |
| `login_test.dart` | 21 | 0 |
| `navegacion_test.dart` (tabla `redirigirPorSesion` + barra) | 132 | 0 |
| `sesion_perfil_test.dart` (401 global, perfil, logout, logout-all) | 17 | 0 |
| `inicios_test.dart` (inicios, estados, distintivo, 0 sesiones) | 16 | 0 |
| `seguridad_accesibilidad_test.dart` | 22 | 0 |
| `escala_extrema_test.dart` (x2,0 en 320x640: 3 inicios + perfil, claro y oscuro; login) | 7 | 0 |
| `widget_test.dart` (smoke de flutter-dev) | 1 | 0 |
| **Total** | **227** | **0** (227 aprobadas) |

`flutter analyze`: **0 avisos**. Helper común: `test/helpers/app_de_prueba.dart`.

## Cobertura
- **Splash**: sin token; vencido por `exp` y dentro del margen de 60 s (reloj falso); `/me` 200 por rol (con `Authorization`); rol desconocido; 401 → login con aviso y almacén vacío; 500/503/red → "Reintentar", token conservado y reintento exitoso.
- **Login**: 8 casos de validación (vacío, formato, >256, >128, contraseña vacía) sin llamadas; contraseña sin recortar; mostrar/ocultar; botón e inputs deshabilitados con indicador y sin doble envío; 401 (limpia contraseña), 429 con cuenta regresiva 3→2→0 y desbloqueo, 400 por campo, red, 500, rol desconocido (logout remoto); éxito por rol → inicio, token/expiración/usuario en el almacén seguro, contraseña nunca almacenada; expiración efectiva = mínima.
- **Navegación**: 128 casos (cargando, error, sin sesión ×2, 3 roles, rol desconocido × 16 rutas, incluidas rutas inexistentes y prefijos falsos como `/administrador`); barra con 3 destinos por rol y navegación entre secciones.
- **401 global** en el GET de inicio de cada rol → login con aviso y almacén vacío; 500 no cierra; expiración local durante el uso.
- **Perfil**: datos de `/me` por rol; error + Reintentar; logout (POST con Bearer, borrado local; también con red caída y 500); logout-all cancelar / confirmar / red (conserva sesión con aviso) / 401.
- **Inicios**: Docente (resumen, lista, vacío), Estudiante (72,5 %, conteos, "En riesgo" solo donde aplica, vacío, matrículas), Administrador (conteos, última sincronización, sin sincronizaciones, detalle Canvas); carga → 500 → Reintentar por rol; error de red.
- **Distintivo** en el inicio y el perfil de cada rol, con la descripción "no existe una integración real".
- **Seguridad**: captura de `debugPrint` y `print` (con sondas) en el recorrido completo de cada rol: sin token, contraseña ni "Bearer"; Dio sin `LogInterceptor`; toda petición salvo el login lleva `Authorization: Bearer`.
- **Accesibilidad/diseño**: oscuro x1.0/x1.5 y claro x1.5 por rol (login con error, inicio, sección y perfil) y splash con error; `Semantics` en Entrar, mostrar contraseña, Reintentar, cierre de sesión, barra, distintivo y conteos; `labeledTapTargetGuideline` y `androidTapTargetGuideline`.

## Defectos
| ID | Sev. | Descripción | Evidencia | Propuesta |
|---|---|---|---|---|
| F10-01 | Baja · **Cerrado** | Desborde horizontal de 66 px con escala de texto 1,5 en la tarjeta de asignatura del Docente. | `lib/features/inicio/presentation/mis_asignaturas_docente.dart:61` (`Row` ícono + "Matriculados: N" dentro de `Wrap`, sin `Flexible`). Falla `... x1.5 Docente` (oscuro y claro). | Envolver el `Text` en `Flexible` o reemplazar el `Row` por un `Text.rich` con `WidgetSpan`. |
| F10-02 | Baja · **Cerrado** | Desborde horizontal de 24 px con escala de texto 1,5 en los conteos del Estudiante ("Justificado: N"). | `lib/features/inicio/presentation/comunes_inicio.dart`, `ConteoEstado` (`Row` con `mainAxisSize.min` dentro de `Wrap`). Falla `... x1.5 Estudiante` (oscuro y claro). | Mismo arreglo: `Flexible` en el `Text` (con `softWrap`). |

Ejecución inicial: 219 pruebas, 4 fallidas (F10-01 y F10-02).

**Regresión (2026-11-13):** flutter-dev agregó `IconoTexto` y cambió `ListaAsync` a `SingleChildScrollView` + `Column`. Las 4 pruebas x1,5 pasan, y también las nuevas x2,0 en 320x640 dp (la fuente de pruebas es más ancha que Roboto, así que es un margen conservador). F10-01 y F10-02 quedan **cerrados**. También se verificó O10-1: con `sesiones == 0`, la tarjeta muestra `sin_sesiones_<id>` ("Aún no hay sesiones procesadas") sin el porcentaje ni los conteos; con `sesiones > 0` muestra ambos. Registro: `.tools/qa-f10-regresion.txt`.

Sin defectos funcionales ni de seguridad.

## Reproducir
```text
cd mobile
flutter analyze
flutter test
```
