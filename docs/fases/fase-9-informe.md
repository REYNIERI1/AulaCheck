# Fase 9 – Reportes, historial y exportación CSV (informe técnico)

**Fecha:** 13-nov-2026 · **Estado:** completada · **Contrato:** [docs/contrato-api.md](../contrato-api.md) (Fase 9) · **QA:** [fase-9-resultados](../qa/fase-9-resultados.md) · **Revisión del usuario:** [revision-usuario.md](../revision-usuario.md)

> El usuario autorizó iniciar esta fase en su ausencia. Las decisiones de diseño que se tomaron (fórmula, umbral de riesgo, formato del CSV…) están en `docs/revision-usuario.md` para que las confirme (P-16).

## Funcionalidades
Son **solo de lectura**, sin migraciones. Los cálculos se hacen sobre las sesiones `Procesada`.
1. **Reporte por asignatura:**
   - por sesión, y por estudiante: conteos por estado, % de asistencia (con y sin justificados), promedio de conexión, minutos e indicador **en riesgo** (menos del 80 %, configurable);
   - totales;
   - filtro de rango (como máximo 366 días);
   - los estudiantes con la matrícula retirada se conservan, marcados.
2. **Historial por estudiante:** por asignatura y por registro. Un Docente solo ve sus asignaturas.
3. **Resumen del estudiante** (`me/resumen-asistencia`): solo los datos propios.
4. **Exportación CSV** (asignatura, sesión e historial):
   - RFC 4180, UTF-8 con BOM, CRLF;
   - protección contra la inyección de fórmulas;
   - cultura invariante;
   - nombres de archivo ASCII;
   - límite de 10 000 filas;
   - sin correos ni motivos de ajustes;
   - un log de exportación sin el contenido.

## Endpoints
| Endpoint | Roles |
|---|---|
| `GET /api/asignaturas/{id}/reportes/asistencia` y `.csv` | Administrador · Docente (dueño) |
| `GET /api/sesiones/{id}/asistencia.csv` | Administrador · Docente (dueño) |
| `GET /api/estudiantes/{id}/historial-asistencia` y `.csv` | Administrador · Docente (solo sus asignaturas) |
| `GET /api/estudiantes/me/resumen-asistencia` | Estudiante |

Anónimo → 401. Estudiante en la gestión → 403. Docente sobre algo ajeno → 404.

## Defectos
No se encontraron defectos nuevos.

## Pruebas
- **2060/2060 en una sola corrida:** 888 unitarias, 267 de base de datos y 905 de integración y E2E. Al empezar la fase eran 1991. Compilación Release con 0 advertencias.
- **Datos conocidos (E2E):**
  - cifras exactas por estudiante: 100 %, 80,00 % en el borde y sin riesgo, 20,00 % en riesgo y una matrícula retirada;
  - totales: 5 sesiones, 20 registros y 70,00 %;
  - la sesión sin procesar se excluye;
  - los filtros funcionan en sus bordes.
- **CSV:**
  - escape;
  - fórmulas;
  - acentos;
  - BOM;
  - el contenido coincide con el JSON.
- **Verificación en vivo:** **31 de 31 OK**.
  - Permisos y validaciones.
  - Una clase real sobre DEMO-IS1, procesada y con un ajuste a Justificado.
  - Reporte de 1 sesión y 5 registros; el % coincide con (P + T) / registros.
  - CSV de asignatura y de sesión, con BOM, CRLF, `attachment` ASCII y sin correos ni motivos.
  - Historial: el docente dueño ve el registro Justificado; un docente ajeno → 404.
  - Limpieza total y huella idéntica.

## Integridad y aislamiento
- **AulaCheckDB:** la huella es idéntica a la del inicio de la fase y quedan 0 datos [QA].
- **PRUEBAS:** 6 filas, sin cambios.
- **SQL Server y estado global:** las 13 comprobaciones sin cambios.
- No quedan procesos de AulaCheck en ejecución y el puerto 5250 está libre.
- **Incidencia:** el agente de QA se cortó una vez por el límite de uso, sin dejar restos.

## Pendientes nuevos
- **P-15:** reportes consolidados de varias asignaturas y exportación a PDF.
- **P-16:** confirmar las decisiones de la Fase 9 (`docs/revision-usuario.md`).
