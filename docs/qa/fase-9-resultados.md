# QA Fase 9: reportes, historial y CSV

Fecha: 2026-11-13. Ejecución en Release, por proyecto, con la memoria medida antes de cada suite (de 4,9 a 5,2 GB libres; sin tiempos de espera).

## Resultado

| Proyecto | Aprobadas | Fallidas |
|---|---|---|
| UnitTests | 888 | 0 |
| IntegrationTests | 905 | 0 |
| DatabaseTests | 267 | 0 |
| **Total** | **2060** | **0** |

La regresión de las 1991 pruebas anteriores está en verde. Hay 69 pruebas nuevas: 20 unitarias, 45 de permisos sin base y 4 E2E sobre AulaCheckDB.

## Pruebas nuevas

- `backend/tests/AulaCheck.UnitTests/Reportes/ReportesPurasTests.cs`:
  - `EscritorCsv`:
    - BOM y CRLF;
    - textos entre comillas y comillas dobladas;
    - inyección de fórmulas (`= + - @ \t \r`);
    - acentos;
    - cultura invariante, con es-HN y coma decimal;
    - fechas con `Z`;
    - límite de 10 000 filas: 10 001 lanza.
  - `CalculadorIndicadores`: el 80,00 % no está en riesgo; 66,67 %; 0 sesiones; umbral configurable; `D2`.
  - `HistorialCsvAsync` con el servicio real: 10 000 filas da OK; 10 001 da 422 `LIMITE_EXPORTACION`.
- `backend/tests/AulaCheck.IntegrationTests/Academico/ReportesPermisosTests.cs`. Usa `SesionesSinBaseApiFactory`, que ahora también reemplaza `IReportesRepository` por un proxy que falla si se usa. Cubre:
  - 401 en las 6 rutas para anónimos y tokens alterados;
  - 403 para Estudiante en las 5 rutas de gestión;
  - 403 para Administrador y Docente en `me/resumen-asistencia`;
  - 400 sin tocar la base cuando `desde > hasta`, el rango es de 366 d + 1 s o 731 d, la fecha no tiene zona o la fecha es inválida.
- `backend/tests/AulaCheck.IntegrationTests/E2E/ReportesE2ETests.cs` (datos conocidos). Escenario:
  - 1 asignatura [QA] con 4 estudiantes;
  - 5 sesiones de 100 min procesadas con el pipeline real (ingesta SIMULADA → motor → ajuste Justificado);
  - 1 sesión Finalizada sin procesar;
  - S4 se retira después.

## Cobertura de los puntos obligatorios

| # | Verificación | Resultado |
|---|---|---|
| 1 | Cifras exactas | OK |
| 2 | CSV | OK |
| 3 | Historial | OK |
| 4 | `me/resumen-asistencia` | OK |
| 5 | Permisos | OK |
| 6 | Validación | OK |
| 7 | Compatibilidad | OK |
| 8 | Regresión | OK |

1. **Cifras exactas.**
   - Por estudiante:
     - S1: 100,00 %.
     - S2: 80,00 %, con una conexión media de 88,00 % y 440 min. Está en el borde y no figura en riesgo.
     - S3: 20,00 % (40,00 % con los justificados), 32,00 % de conexión y 160 min. Está en riesgo.
     - S4: retirado, 80,00 %, 91,00 % de conexión y `matriculaActiva = false`.
   - Totales: 5 sesiones y 20 registros (12 P, 2 T, 5 A, 1 J), 70,00 % de asistencia y 1 estudiante en riesgo.
   - Por sesión: 75 / 50 / 75 / 75 / 75 %.
   - La sesión no procesada no cuenta.
   - Filtros `desde ≤ inicio < hasta` en sus bordes exactos:
     - `[X2, X4)` devuelve X2 y X3;
     - con `desde + 1 tick` solo queda X3;
     - con un solo límite también funciona.
2. **CSV.**
   - Formato: BOM y CRLF; encabezados exactos en los 3 tipos.
   - Contenido:
     - las filas coinciden con el JSON;
     - fechas `yyyy-MM-ddTHH:mm:ssZ`;
     - no aparecen correos ni el motivo del ajuste.
   - Cabeceras: `text/csv; charset=utf-8` y `Content-Disposition` ASCII con los nombres del contrato.
   - Título hostil (`=HYPERLINK(...)` con coma, comillas, salto de línea y acentos): sale escapado y con el prefijo `'`.
   - Sesión sin procesar → 422 `SESION_NO_PROCESADA`.
   - El límite de 10 000 / 10 001 filas se probó con pruebas unitarias.
3. **Historial.**
   - Admin y docente dueño: 200 con 5 registros e indicadores exactos; el retirado conserva sus filas.
   - Docente ajeno: 404.
   - `asignaturaId` ajeno: 404.
   - Estudiante inexistente: 404.
   - Admin con un estudiante sin filas: 200 vacío. El mismo caso para el Docente: 404.
4. **`me/resumen-asistencia`.**
   - Devuelve solo lo propio.
   - La asignatura activa con 0 sesiones aparece en 0,00 % y sin riesgo.
   - Se ordena por código.
   - Un usuario sin ficha recibe `[]`.
5. **Permisos con tokens reales.**
   - Docente ajeno: 404. Estudiante: 403. Anónimo: 401.
   - Token revocado con `logout`: 401, tanto en JSON como en CSV y en `me/resumen`.
6. **Validación.**
   - Exactamente 366 días: 200.
   - 366 días + 1 s: 400.
   - `desde > hasta`: 400.
   - Sin zona: 400.
   - Se probó en las 5 rutas con rango.
7. **Compatibilidad.**
   - Los datos no cambian: la huella de `CanvasE2E` es idéntica antes y después.
   - Demo:
     - asignatura demo 1: 200 con totales en 0;
     - su CSV: solo encabezados;
     - CSV de la sesión demo 1: 422 `SESION_NO_PROCESADA`.
   - DEMO-IS1:
     - reporte: 200;
     - estudiante importado por CanvasSimulator: 200 vacío para el Admin y 404 para docente02.
   - estudiante01 (demo): `me/resumen` con todas las asignaturas en 0 sesiones.
8. **Regresión.** Ver la tabla de resultados.

## Defectos

No hay defectos nuevos.

## Integridad

- La huella de `database\verificacion\huella-datos.sql` es **idéntica** a `.tools\huella-datos-antes-fase9.txt` al inicio (`.tools\qa-f9-huella-inicio.txt`) y al final (`.tools\qa-f9-huella-final.txt`).
- Quedan 0 filas en cada caso:
  - asignaturas, estudiantes y usuarios [QA];
  - Asistencias;
  - AjustesAsistencia;
  - AuditoriaSesiones;
  - VinculosParticipante.
- La sesión demo 1 sigue `Finalizada`.
- La limpieza se hace en el orden de las FK de la Fase 8: `LimpiarAsync` del escenario y `BorrarAcademicosQaAsync` del fixture.
- No queda ningún proceso de prueba en marcha.
