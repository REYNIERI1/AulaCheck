# QA Fase 11 – Flutter docente (pruebas de widgets y prueba guiada)

Fecha: 2026-11-15 · Flutter 3.47.5. Canvas y Zoom son **simulados** (ZoomSimulator); no hay integración real.

## Resultado
| Bloque | Pruebas | Fallidas |
|---|---|---|
| Fases anteriores (`mobile/test/`, Fase 10) | 227 | 0 |
| `fase11_flujo_test.dart` (flujo completo x1,0 claro y x2,0 oscuro 320×640; Administrador; transición; Estudiante) | 5 | 0 |
| `fase11_sesiones_test.dart` (lista, formularios, detalle, navegación) | 49 | 0 |
| `fase11_asistencia_test.dart` (simulador, asistencia, dashboard, parámetros) | 34 | 0 |
| **Total `flutter test`** | **315** | **0** |
| Prueba guiada en `emulator-5556` + API real (`mobile/integration_test/`, 2 partes) | 2 | 0 |

`flutter analyze`: 0 avisos. Helper nuevo: `test/helpers/backend_fase11.dart` (backend falso con estado e inyección de fallos por `METODO /ruta`).
Cambio permitido fuera de las carpetas de QA: `integration_test` (SDK) en `dev_dependencies` de `mobile/pubspec.yaml`.

## Parte A – cobertura de widgets
1. **Lista:** `asignaturaId`, `estado` y `pagina` en la consulta; cada filtro reinicia a la página 1; conteo "Mostrando n de total"; "Cargar más"; vacío; error + Reintentar; un fallo al cargar más conserva la lista.
2. **Formularios:** validación local (título vacío y >150, fecha, hora, duración 14/481, tolerancia 61, % 101, inicio en el pasado con el reloj inyectado; recurrentes: sin días, rango invertido, >183 días) sin llamadas; envío en UTC con `Z`, fin = inicio + duración, opcionales; recurrentes con fechas ISO, días ordenados y `HH:mm`; `CONFLICTO_HORARIO` (detail), `INICIO_EN_PASADO`, `ASIGNATURA_INACTIVA`, `OPERACION_CONCURRENTE`, `LIMITE_RECURRENCIA`, `HORA_LOCAL_INVALIDA`, código sin mapeo (detail), 500, 400 por campo y 400 sin campo visible; sin doble envío.
3. **Detalle:** acciones visibles en los 5 estados; `FUERA_DE_VENTANA`, `DOCENTE_CON_SESION_EN_CURSO`, `OPERACION_CONCURRENTE`, red; `TRANSICION_NO_PERMITIDA` refresca (iniciar/finalizar y procesar); confirmación cancelada; cancelar con motivo; editar (precarga, PUT, `SESION_NO_EDITABLE`); error al cargar.
4. **Simulador:** crear reunión y `REUNION_EXISTENTE`; no disponible en Programada; escenario en EnCurso y Finalizada (modo `Escalado`, resultado); aleatorio (rangos y cuerpo); `ERROR_SIMULADOR`, `CONTEXTO_INVALIDO`, `LIMITE_EVENTOS`, `SESION_NO_ACTIVA`; vincular con `PARTICIPANTE_YA_IDENTIFICADO` y `ESTUDIANTE_NO_MATRICULADO`; participaciones en hora local; línea de tiempo; secciones vacías; distintivo "Datos simulados" en la sección de la reunión en todos los estados.
5. **Asistencia:** vista previa con y sin advertencia (sin ajuste); `MARGEN_EVENTOS_PENDIENTE` con "Disponible desde" en hora local; `SESION_CORTA_REQUIERE_ADMINISTRADOR`; Administrador confirma (reenvía con `confirmarSesionCorta: true`) o rechaza (no reenvía); lista procesada; ajuste (estado y motivo obligatorios, motivo en blanco, `ESTADO_SIN_CAMBIO`, éxito, cancelar); historial con datos y vacío; recalcular (cambios, sin cambios, error).
6. **Dashboard:** tarjetas, barras, dona, leyenda textual con conteos, `Semantics` de ambos gráficos, lista en riesgo, sin riesgo, vacío, error + Reintentar.
7. **Parámetros:** Docente solo lectura (sin campos ni botón); Administrador valida, guarda (PUT) y ve el error del servidor.
8. **Navegación:** `redirigirPorSesion` con las rutas nuevas para los 3 roles; el Estudiante que navega a 4 rutas nuevas vuelve a su inicio sin llamar a `/api/sesiones`; el Docente no entra a `/admin/asignaturas`; el Administrador entra por `tarjeta_asignaturas`.
9. **Escala 2,0 en 320×640 y tema oscuro:** flujo completo, detalle con diálogos, formulario de edición y dashboard, sin desbordes.

## Parte B – prueba guiada (emulador exclusivo `emulator-5556`, API real en 5250)
Archivos: `integration_test/fase11_guiada_1_docente_test.dart`, `fase11_guiada_2_admin_test.dart` y `ayudas_guiada.dart`.
Ejecución: `flutter test integration_test/<archivo> -d emulator-5556 --dart-define=QA_PASSWORD=<demo> --dart-define=QA_TITULO="[QA] …"`. La contraseña se leyó del seeder en tiempo de ejecución; no quedó en archivos ni registros (verificado).

| Paso | Lo que mostró la app | Base de datos (`sqlcmd`, solo lectura) |
|---|---|---|
| 1. docente02 crea la sesión en DEMO-IS1 (14:37 local, 15 min) | Programada | `InicioProgramadoUtc` 20:37, fin 20:52, parámetros 10 / 75 no personalizados; auditoría `Creada` |
| Reunión simulada | ZoomSimulator, `SIM-ZOOM-S12515-…`, 0 eventos, con distintivo | 1 reunión, mismo Id externo |
| Iniciar | En curso | `InicioRealUtc` 20:35:52; auditoría `Iniciada` |
| Escenario `no-identificados` | 10 recibidos, 10 nuevos, 10 aceptados, 0 rechazados, 2 participaciones, 3 no identificados | 10 eventos `Aceptado`; participaciones de los estudiantes 1 y 5 |
| Vincular `SIM-P-0101` → estudiante 6149 | "Participante vinculado."; quedan 0102 y 0103; aparece la participación de 6149 | 1 vínculo (0101 → 6149, usuario 2); no identificados 0102 y 0103; participaciones 1, 5 y 6149 |
| Finalizar | Finalizada; duración real 1,28 min | `FinRealUtc` 20:37:09 (76,7 s) |
| Vista previa | advertencia de margen; 2 presentes, 3 ausentes, total 5, 40 % | 5 matrículas activas |
| Procesar (Docente, dentro del margen) | "Aún no se puede procesar. Disponible desde: 15 nov 2026, 14:52." | FinReal + 15 min = 20:52:09 UTC; sigue Finalizada, sin asistencias |
| 2. Administrador procesa (tras el margen) | pidió la confirmación de sesión corta; Procesada | Procesada; auditoría `AsistenciaProcesada` (admin) |
| Lista con explicación | 1 y 5 Presente (80,84 %), 6147 y 6148 Ausente (0 %), 6149 Ausente (69,11 %); explicación en las 5 filas | mismos estados, minutos y porcentajes |
| Ajuste manual del estudiante 1 → Justificado | marca "Ajuste manual"; historial "Presente → Justificado", motivo y autor | 1 ajuste con ese motivo y `EsAjusteManual = 1` |
| Recalcular | 0 actualizadas, 5 sin cambios, 1 manual conservada | el ajuste sigue; auditoría `AsistenciaRecalculada` |
| Dashboard | 1 sesión procesada, 20 %, 4 en riesgo (umbral 80 %); leyenda 1 / 0 / 3 / 1 | totales Presente 1, Ausente 3, Justificado 1 |

Resultado: **las 2 partes pasan** y todo lo mostrado coincide con la base.

## Integridad y limpieza
- Limpieza transaccional en el orden de las FK (`.tools/qa-f11-limpieza.sql`), solo lo creado por la prueba: 1 ajuste, 5 asistencias, 3 participaciones, 1 vínculo, 10 eventos, 1 reunión, 6 auditorías, 1 sesión `[QA]` y 2 tokens revocados.
- Huella `database/verificacion/huella-datos.sql`: **idéntica** a `.tools/huella-datos-antes-fase11.txt` antes de empezar y después de limpiar.
- Al terminar: emulador `emulator-5556` detenido, API detenida y puerto 5250 libre. No se tocó `Pixel_8_Pro` ni se usó `adb kill-server`.

## Defectos
Ninguno de producción.

Observaciones (no son defectos):
- **O11-1:** la sesión de la prueba duró 1,28 min (menos que el mínimo de 5), así que el camino de sesión corta se probó de verdad; no se probó en el emulador una sesión de duración normal.
- **O11-2:** la prueba guiada escribe en `AulaCheckDB` (no hay base de pruebas aparte); depende de la limpieza posterior. Si una ejecución se interrumpe, hay que ejecutar `.tools/qa-f11-limpieza.sql` y comparar la huella.

## Reproducir
```text
cd mobile
flutter analyze
flutter test
# Guiada (API en 5250 y emulator-5556 en marcha); parte 2 después de FinReal + 15 min:
flutter test integration_test/fase11_guiada_1_docente_test.dart -d emulator-5556 --dart-define=QA_PASSWORD=... --dart-define=QA_TITULO="[QA] F11 guiada"
flutter test integration_test/fase11_guiada_2_admin_test.dart   -d emulator-5556 --dart-define=QA_PASSWORD=... --dart-define=QA_TITULO="[QA] F11 guiada"
```
