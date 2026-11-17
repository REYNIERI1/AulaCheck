# Fase 8 – Motor de asistencia y ajustes manuales (informe técnico)

**Fecha:** 13-nov-2026 · **Estado:** completada · **Contrato:** [docs/contrato-api.md](../contrato-api.md) (Fase 8) · **QA:** [fase-8-resultados](../qa/fase-8-resultados.md) · **Pendientes:** [pendientes.md](../pendientes.md)

## Funcionalidades
1. **Motor puro (`MotorAsistencia`):**
   - usa el horario **real** y nunca el programado;
   - recorta los intervalos a la ventana real y une los que se solapan o se tocan, sin duplicar minutos;
   - calcula minutos, porcentaje, primera entrada, última salida y reconexiones;
   - estado: **Ausente** si el porcentaje es menor que el mínimo; si no, **Tarde** si la primera entrada supera la tolerancia; si no, **Presente**. Las comparaciones son estrictas;
   - usa los parámetros **de la sesión**, no los de la asignatura.
2. **Universo:** los matriculados activos más los estudiantes con conexiones. Quien nunca ingresó queda Ausente con 0 %.
3. **Procesar** (`Finalizada → Procesada`, solo manual):
   - exige esperar `FinReal + 15 min`;
   - una sesión de menos de 5 min reales exige la confirmación explícita del **Administrador**;
   - nunca usa el horario programado.
4. **Vista previa** sin escritura, con la advertencia del margen pendiente.
5. **Recálculo explícito:** conserva los ajustes manuales, informa los cambios y es idempotente.
6. **Ajustes manuales** (Administrador o docente dueño): cualquiera de los 4 estados, con motivo obligatorio y registro transaccional en `AjustesAsistencia`.
7. **Explicación** por estudiante: código y texto con cifras.
8. **Resumen** por sesión: totales y % de asistencia, con y sin justificados.
9. **Consulta del Estudiante:** solo su propia asistencia, sin los motivos de los ajustes.
10. **Auditoría:** las acciones `AsistenciaProcesada` y `AsistenciaRecalculada` en `AuditoriaSesiones`.
11. **Concurrencia:** el bloqueo de sesión de la Fase 7, una transición atómica y todo en una sola transacción.

## Endpoints
| Endpoint | Roles |
|---|---|
| `GET /api/sesiones/{id}/asistencia/vista-previa` | Administrador · Docente (dueño) |
| `POST /api/sesiones/{id}/asistencia/procesar` | Administrador · Docente (dueño); sesión corta: solo Administrador con confirmación |
| `POST /api/sesiones/{id}/asistencia/recalcular` | Administrador · Docente (dueño) |
| `GET /api/sesiones/{id}/asistencia` · `.../resumen` | Administrador · Docente (dueño) |
| `PATCH /api/sesiones/{id}/asistencia/{estudianteId}` | Administrador · Docente (dueño) |
| `GET /api/sesiones/{id}/asistencia/{estudianteId}/ajustes` | Administrador · Docente (dueño) |
| `GET /api/estudiantes/me/asistencias` | Estudiante |

Anónimo → 401. Estudiante en los demás endpoints → 403. Docente sobre una sesión ajena → 404. Se mantienen el JWT, la revocación y el RBAC.

## Datos
- Se reutilizan `Asistencias` y `AjustesAsistencia` sin cambios.
- Migración **`Fase8AuditoriaAsistencia`**, aditiva y aplicada solo en AulaCheckDB con el destino verificado: solo amplía el CHECK de `AuditoriaSesiones.Accion`. Su `Down` tiene una guarda.
- Configuración nueva: `Asistencia:DuracionMinimaMinutos` (5).

## Defectos
| Id | Descripción | Estado |
|---|---|---|
| D8-1 (baja) | Un 547 por CHECK al guardar respondía 404 "La sesión no existe" | Corregido: CHECK → 500 sin detalles y con log; FK → 409 `CONFLICTO_CONCURRENTE`. Hay regresión |
| O8-1 | Escala decimal distinta entre `procesar` (`100`) y las consultas (`100.00`) | Corregido: 2 decimales fijos en todas las respuestas |
| Intermitente | `Concurrencia_NProcesar_AjusteContraRecalculo_YProcesarContraIngesta` falló 1 vez en la corrida completa (696 ms) | **Explicado y corregido, solo en las pruebas.** El generador de semanas de las E2E podía sortear dos veces la misma semana (~0,77 % de las ejecuciones) y la creación de la sesión recibía 409 `CONFLICTO_HORARIO`. Se reprodujo de forma determinista. Ahora las semanas no se repiten dentro del proceso. En producción no hay carrera: las comprobaciones se repiten dentro del bloqueo. Validado con 8 de 8 rondas y 856/856 |

## Pruebas
- **1991/1991:** 868 unitarias, 267 de base de datos y 856 de integración y E2E. Al empezar la fase eran 1940. Compilación Release con 0 advertencias.
- **Cubierto:**
  - bordes exactos de tolerancia y porcentaje;
  - solapados, contiguos y duplicados;
  - recorte a la ventana, intervalo abierto, sin conexión y duración 0;
  - universo;
  - margen de 15 min y sesión corta;
  - vista previa sin escritura;
  - recálculo que conserva los ajustes;
  - ajustes y su historial, y auditoría;
  - permisos;
  - procesar en paralelo (1 × 200);
  - compatibilidad con CanvasSimulator y ZoomSimulator.
- **Verificación en vivo** con la API real: **32 de 32 OK**.
  - Una clase real de 3 min sobre DEMO-IS1 con el escenario `llegada-tarde`.
  - Procesar en curso → 409. Antes de `FinReal + 15` → 422 con `disponibleDesdeUtc`.
  - Sesión corta: Docente → 422; Administrador sin confirmación → 422; con confirmación → 200.
  - Resultado: 3 Presente, 1 Tarde y 1 Ausente (80 %). Repetir el proceso → 409.
  - Ajuste a Justificado con su historial. Recalcular conserva el ajuste; el segundo recálculo da 0 cambios.
  - Auditoría sin correos. Un evento posterior al proceso se rechaza (`ASISTENCIA_PROCESADA`).
  - La vista previa de la sesión demo 1 (5 Presente y 6 Ausente) no escribe nada.
  - Limpieza total.

## Integridad y aislamiento
- **AulaCheckDB:**
  - la huella es idéntica a la del inicio de la fase;
  - 0 Asistencias, 0 AjustesAsistencia, 0 AuditoriaSesiones y 0 datos [QA];
  - la sesión demo 1 sigue `Finalizada`;
  - 6 migraciones (la Fase 5 no agregó ninguna).
- **PRUEBAS:** 6 filas, sin cambios.
- **SQL Server:** sin cambios. La única diferencia es la fecha de `tempdb`, que SQL Server recrea al arrancar, y la PC se reinició a las 04:19.
- **Estado global:** las 13 comprobaciones sin cambios.
- **Durante la fase:**
  - El usuario cerró Android Studio para liberar memoria (de ~500 MB a 2,6 GB libres).
  - La PC se apagó y se reinició; el trabajo continuó sin restos y la base quedó intacta.
- No quedan procesos de AulaCheck en ejecución y el puerto 5250 está libre.

## Pendientes nuevos
- **P-13:** revertir un ajuste manual al cálculo automático.
- **P-14:** vincular participantes con la sesión ya `Procesada`.
