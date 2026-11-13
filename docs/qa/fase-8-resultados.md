# Fase 8 – Resultados de QA: motor de asistencia y ajustes manuales

Fecha: 2026-11-13. Fuente de verdad: `docs/contrato-api.md`, sección "Fase 8", con las decisiones de backend-dev indicadas por el coordinador. Código bajo prueba: el árbol sin commit sobre el tag `fase-7`.

## Resumen
| Proyecto (Release, por separado) | Antes | Después | Memoria libre antes |
|---|---|---|---|
| UnitTests | 852 (2 fallos esperados: acciones 7 y 8) | **868/868** | 3071 MB |
| DatabaseTests | 264 (1 fallo esperado: 6.ª migración) | **267/267** | 3127 MB |
| IntegrationTests | 824 | **856/856** (2 min 42 s; mín. 2337 MB) | 2904 MB |
| **Total** | 1940 | **1991/1991** | |

- **Defectos:** 1 (D8-1, baja) — **corregido y verificado**. **Observaciones:** 2 (O8-1 cerrada).
- **Integridad:** huella **idéntica** a `.tools\huella-datos-antes-fase8.txt`; 0 asistencias, 0 ajustes, 0 auditorías, 0 vínculos de participante; la sesión demo 1 sigue `Finalizada` con sus 12 participaciones; 0 datos [QA]. No hubo tiempos de espera por memoria.

## Archivos
- **Nuevos:**
  - `backend/tests/AulaCheck.UnitTests/Asistencia/MotorAsistenciaTests.cs`: motor y explicaciones.
  - `backend/tests/AulaCheck.IntegrationTests/E2E/AsistenciaE2ETests.cs`: 8 E2E contra la base real.
  - `backend/tests/AulaCheck.IntegrationTests/Academico/AsistenciaPermisosTests.cs`: 401/403 y 400 sin tocar la base.
- **Ajustados:**
  - `SesionesFase6DominioTests`: acciones 7 y 8; la 9 es la inválida.
  - `EstructuraTests`: 6 migraciones.
  - `ZoomFase7Tests`: el CHECK de `Accion` con las 2 acciones nuevas.
  - Infraestructura de las E2E:
    - reloj falso también en `AsistenciaService`;
    - limpieza AjustesAsistencia → Asistencias antes de los datos de Zoom;
    - huella con las dos tablas;
    - proxy `SinBase` del repositorio de asistencia.

## Cobertura (12 puntos)
| # | Resultado |
|---|---|
| 1 Motor | Bordes de tolerancia: llegar en el límite exacto es Presente; +1 tick es Tarde. Bordes del porcentaje: exactamente 75 % no es Ausente; 74,99 % sí. Orden Ausente → Tarde → Presente. Intervalos solapados, contiguos y duplicados sin doble cómputo. Recorte a la ventana real; un intervalo abierto se cierra en FinReal. Sin conexión → 0 %. Duración 0 → `SESION_SIN_DURACION`. Redondeo a 2 decimales (66,67 % y 0,01). Reconexiones. Usa los parámetros de la sesión. Explicaciones con coma decimal y 2 decimales, y `AJUSTE_MANUAL` con el cálculo automático. OK |
| 2 Universo | Un matriculado sin conexión → Ausente con 0 %. Un estudiante con participaciones y la matrícula retirada entra (Presente). OK |
| 3 Procesar | Margen: `FinReal + 15 − 1 tick` → 422 `MARGEN_EVENTOS_PENDIENTE` con `disponibleDesdeUtc` exacto; `+15` → 200. Sesión corta de 4 min: el margen va antes; Docente → 422 `…ADMINISTRADOR`; Administrador sin confirmación → 422 `…CONFIRMACION`; con confirmación → 200, con la duración real (4) y nunca la programada. Duración 0 → todos Ausente. Repetir → 409 con `estadoActual`. Programada, EnCurso y Cancelada → 409. 0 estudiantes → totales y porcentajes en 0. OK |
| 4 Vista previa | Huella idéntica antes y después. Advertencia de margen dentro de él. Anticipa exactamente lo que guarda el proceso. EnCurso → 422 `SESION_NO_FINALIZADA`. Sesión demo 1: 200 (11 filas: 5 Presente y 6 Ausente) sin escribir nada. OK |
| 5 Recálculo | Caso con 1 fila nueva (matrícula nueva), 2 actualizadas, 3 manuales conservadas y 1 fila de un estudiante fuera del universo conservada idéntica; `cambiosDeEstado` con solo el Id. Un manual (Justificado) conserva su estado y actualiza sus métricas. Un 2.º recálculo da 0 cambios, con las filas idénticas (ni `CalculadoEnUtc` cambia), y también se audita. OK |
| 6 Ajustes | Los 4 estados. Motivo obligatorio, recortado y de hasta 500; 501, vacío y estado inválido → 400. Orden 404 fila → 422 `ESTADO_SIN_CAMBIO`. Fila en `AjustesAsistencia` en la misma transacción. Historial cronológico con el usuario (sin correo). Ajustes sucesivos. `SESION_NO_PROCESADA` en consultar, resumen, recalcular y PATCH sobre una sesión Finalizada. OK |
| 7 Auditoría | `AsistenciaProcesada` (totales, duración, `sesionCorta` y `confirmarSesionCorta`) y `AsistenciaRecalculada`, sin correos, nombres, cuentas ni motivos. OK |
| 8 Permisos | Anónimo → 401 y Estudiante → 403 en los 7 endpoints. Docente ajeno → 404 en los 7, sin cambios. `me/asistencias`: Administrador y Docente → 403; el Estudiante ve solo las suyas y solo de sesiones Procesada (no las de una Finalizada); el DTO no incluye el motivo; `?asignaturaId=0` → 400. OK |
| 9 Concurrencia | 8 procesar → 1 × 200 y 7 × 409, 5 filas y 1 auditoría. Ajuste contra recálculo → ambos 200, el manual se conserva y el recálculo siguiente no cambia nada. Procesar contra ingesta (3 rondas) → consistente: en las 3 ganó el proceso y la ingesta quedó `ASISTENCIA_PROCESADA`; el recálculo no cambia nada. OK |
| 10 Resumen | `porcentajeAsistencia` 60 % (3 de 5); con justificados aparte. Total 0 → 0. OK |
| 11 Compatibilidad | Sesión [QA] sobre DEMO-IS1 con el escenario `llegada-tarde`: todos los matriculados activos (importados DEMO-100x incluidos) con el resultado esperado (2 Presente, 1 Tarde y el resto Ausente); línea base de Canvas idéntica. OK |
| 12 Regresión | 1940 → 1991, todas en verde. OK |

## Defectos
### D8-1 (baja; backend-dev): un 547 por CHECK al guardar la asistencia responde 404 "La sesión no existe" — CORREGIDO (ver "Regresión de las correcciones")
- **Pasos:** procesar una sesión Finalizada (fuera del margen) con un interceptor que, antes del guardado, pone una fila nueva de `Asistencias` en un estado fuera de `CK_Asistencias_Estado`.
- **Esperado:** un error que no diga que la sesión no existe (500 genérico, o 409/422 con un código propio).
- **Obtenido:** **404 "La sesión no existe."**, aunque la sesión existe. Nada queda a medias: rollback total, la sesión sigue Finalizada, la huella es idéntica y, sin el fallo, el proceso funciona.
- **Causa:** `AsistenciaService.GuardarAsync` (`backend/src/AulaCheck.Application/Asistencia/AsistenciaService.cs`, línea 720) traduce cualquier resultado que no sea `Duplicado` (incluido `ReferenciaInvalida`, que es un 547 por FK o CHECK) a `NoEncontrado(MensajeSesionNoEncontrada)`.
- **Evidencia:** `AsistenciaE2ETests.Defecto_D8_1_Check547AlGuardar_…`, que fija el comportamiento observado; cambiarla cuando se corrija.
- **Severidad baja:** solo ocurre con un defecto previo (un valor inválido calculado) o con datos borrados en paralelo. El problema es que el 404 lo oculta.
- **Propuesta:** distinguir el 547 por CHECK (error interno: 500 y log de advertencia) del 547 por FK (por ejemplo, 409 `OPERACION_CONCURRENTE`). Reservar el 404 para cuando la sesión realmente no existe.

## Observaciones
- **O8-1 (informativa) — CERRADA (ver "Regresión de las correcciones"):** las cifras decimales de la respuesta de `procesar` (calculadas en memoria: `100`) y las de `GET asistencia`/`resumen` (leídas de la base: `100.00`) tienen la misma magnitud pero distinta escala en el JSON. Numéricamente son iguales; un cliente que compare texto vería diferencias. Las E2E comparan los valores normalizados.
- **O8-2 (informativa; pruebas):** durante la redacción, el reloj falso no llegaba a `AsistenciaService`, que se registra aparte, y la limpieza no conocía las tablas de asistencia. Ambas cosas se corrigieron en la infraestructura de pruebas. No son defectos de producción.

## Integridad final
- `huella-datos.sql` es **idéntica** al inicio y a `.tools\huella-datos-antes-fase8.txt` (`.tools\qa-f8-huella-final.txt`).
- 2 sesiones (la 1 sigue Finalizada y no se procesó de forma persistente), 12 participaciones y 26 eventos.
- 0 en Asistencias, AjustesAsistencia, AuditoriaSesiones y VinculosParticipante.
- 0 datos [QA].

Restricciones respetadas:
- sin código de producción ni commits;
- Android Studio y el emulador no se tocaron;
- temporales solo en `.tools`.
- Salidas: `.tools\qa-f8-unit.txt`, `.tools\qa-f8-db.txt`, `.tools\qa-f8-int.txt` y `.tools\qa-f8-mem.csv`.

## Regresión de las correcciones
- **D8-1 — CERRADO.** `AsistenciaE2ETests.D8_1_Corregido_…` usa el interceptor `Violacion547EnAsistencia`.
  - **547 por CHECK** al procesar, recalcular (fila nueva por una matrícula nueva) o ajustar (fila nueva en `AjustesAsistencia`):
    - responde **500** sin detalles (ni `CK_` ni `547`);
    - hace rollback total: huella idéntica y la sesión sigue Finalizada;
    - deja 3 logs Warning **8005** que solo llevan `SesionId`.
  - **547 por FK** (estudiante inexistente en una fila nueva) al procesar y al recalcular → **409 `CONFLICTO_CONCURRENTE`**, sin cambios.
  - El **404** queda solo para la sesión o la fila inexistentes.
  - La Fase 5 (`SincronizacionCanvasE2ETests.Error547_…`), que comparte la clasificación `ErroresSql.EsClaveForanea`, sigue en verde (4 de 4).
- **O8-1 — CERRADA.**
  - `procesar`, la vista previa (filas y resumen), `GET asistencia` y `resumen` coinciden ahora **textualmente**, con 2 decimales fijos: `"minutosConectado":100.00`, `0.00`, `"duracionRealMinutos":100.00` y `"porcentajeAsistencia":60.00`.
  - Se quitó la normalización numérica de la prueba.

| Suite (Release, por separado) | Memoria libre antes | Resultado |
|---|---|---|
| UnitTests | 4619 MB | 868/868 |
| DatabaseTests | 4597 MB | 267/267 |
| IntegrationTests | 3970 MB | 856/856 (2 min 44 s) |
| **Total** | | **1991/1991** |

**Integridad:**
- huella **idéntica** (`.tools\qa-f8r-huella-final.txt`);
- 0 en Asistencias, AjustesAsistencia, AuditoriaSesiones y VinculosParticipante;
- 0 datos [QA];
- ningún proceso de pruebas en marcha.

## Fallo intermitente de `Concurrencia_NProcesar_AjusteContraRecalculo_YProcesarContraIngesta` (analizado y corregido; era de la prueba)
- **Síntoma:** un fallo en 1 corrida completa de la solución (696 ms, 5 GB libres). No se reprodujo en 6 rondas de la clase ni en 2 corridas completas.
- **Revisión de la concurrencia:** todos los desenlaces válidos ya estaban contemplados, y no hay ninguna carrera en producción.
  - **N procesar:** se acepta 409 `TRANSICION_NO_PERMITIDA` u `OPERACION_CONCURRENTE`.
  - **Ajuste contra recálculo:** los dos órdenes dejan el manual Justificado y el recálculo siguiente sin cambios.
  - **Procesar contra ingesta:** la aserción depende de `aceptados`: si la ingesta gana es Presente; si gana el proceso, la ingesta queda `ASISTENCIA_PROCESADA` y es Ausente.
  - **Producción:** procesar, ajustar e ingerir repiten dentro del bloqueo `AulaCheck:Zoom:Sesion:{id}` las comprobaciones que hacen fuera de él, y la vista previa solo lee.
- **Causa real (infraestructura de pruebas):**
  - `SesionesE2E.SemanaAleatoria()` sorteaba en cada llamada, con independencia, una de 780 semanas.
  - Esta prueba crea 4 sesiones de docente01, todas a las 14:00 del lunes de su semana sorteada. Si dos sorteos coinciden, `CrearSesionAsync` recibe **409 `CONFLICTO_HORARIO`**.
  - Probabilidad de coincidencia en esta prueba: 1 − (779·778·777)/780³ ≈ **0,77 %** por ejecución. El mismo riesgo, menor, existía en otras E2E que preparan varias sesiones.
- **Reproducción determinista:** con una semana fija forzada por una variable de proceso temporal, ya retirada, la prueba falla así: "Esperado 201, obtenido 409 … El horario se solapa con otras sesiones no canceladas del mismo docente" (`.tools\qa-f8-flake-repro.txt`).
- **Corrección (solo pruebas):** `SemanaAleatoria()` recorre ahora las 780 semanas con un paso de 41, desde un inicio aleatorio.
  - 41 es coprimo con 780, así que no se repite ninguna semana en el proceso.
  - Entre llamadas hay unos 287 días, más que el mayor desfase que usan las pruebas (216 días).
- **Verificación:**
  - `AsistenciaE2ETests` en bucle: 8 de 8 rondas en verde.
  - IntegrationTests completo: **856/856** (4858 MB libres; `.tools\qa-f8-flake-int.txt`).
  - Huella **idéntica** y 0 datos [QA].
