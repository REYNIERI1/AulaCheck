# QA Fase 13 – Integral final (3 roles, emulador y API reales)

Fecha: 2026-11-16 · `emulator-5556` + API en 5250. Canvas y Zoom son **simulados**. Flutter 323/323 y backend 2060/2060 (sin cambios, no se repitieron).

## Resultado
- **5 pruebas integrales aprobadas** (`mobile/integration_test/fase13_1…5`, ayudas en `ayudas_f13.dart`), más las comprobaciones de API y base. Todas con la UI real; la contraseña demo se leyó del seeder y no queda en ningún archivo ni registro.
- Una ejecución previa de la parte 4 falló por una expectativa mía (encabezados sin comillas; ver O13-2). Se ajustó la prueba y pasó.
- Defectos de producción: **ninguno**.

## Flujo (una sola espera de 15 min)
1. **Docente02, DEMO-IS1:** inicio (2 asignaturas · 14 estudiantes), crea la sesión `[QA] F13 integral`, la reunión simulada, la inicia y ejecuta `llegada-tarde` (Escalado). Resultado: 10 eventos aceptados y 5 participaciones; no hubo no identificados, así que no se vinculó (el vínculo se probó en la Fase 11). Finaliza, vista previa con la advertencia y el procesamiento da `MARGEN_EVENTOS_PENDIENTE` ("Disponible desde 21:03", que es FinReal + 15 min).
2. **Administrador (durante la espera):** cifras, lista, parámetros (editados a 15/80 y restaurados a 10/75; la base confirma 10/75), Canvas solo lectura, perfil y cierre de sesión.
3. **Administrador (tras el margen):** pidió la confirmación de sesión corta; Procesada; lista con explicación en las 5 filas; ajuste a Justificado del estudiante01 (el estado y el motivo son obligatorios); historial; recalcular conserva el ajuste.
4. **Docente02:** dashboard, reportes con rango sin datos y con datos, "Solo en riesgo", historial del estudiante y los 3 CSV.
5. **Estudiante01 (P-22):** descrito abajo.

## Coherencia de datos (app = API = base)
| Cifra | App | API | Base |
|---|---|---|---|
| Admin: asignaturas / estudiantes / usuarios | 4 / 15 / 11 | 4 / 15 / 11 | 4 / 15 / 11 |
| Admin: Sesiones hoy | 1 | 1 | 1 |
| Docente: estudiantes en sus 2 asignaturas | 14 | 5 + 9 | 14 |
| Parámetros DEMO-IS1 | 10 / 75 | – | 10 / 75.00 |
| Estudiante01 % asistencia y Asistencia global (hero, tarjeta, perfil) | 0 % | 0.00 | 0 (Justificado) |
| Estudiante01 conteos P / T / A / J | 0 / 0 / 0 / 1 | 0 / 0 / 0 / 1 | Justificado, EsAjusteManual = 1 |
| Estudiante01 minutos / % de conexión | 1,04 / 89,53 | 1.04 / 89.53 | 1.04 / 89.53 |
| Dashboard: sesiones, % general, en riesgo | 1 · 20 % · 4 | 1 · 20.00 · 4 | 1 sesión · 1P/3A/1J · 4 con < 80 % |
| Reporte "Solo en riesgo" | 4 tarjetas (1, 6147, 6148, 6149) | `enRiesgo` en los mismos 4 | – |

El estudiante01 sale "En riesgo" con 0 %. Es lo esperado: la API no cuenta los justificados en el porcentaje (con justificados sería 100 %).

## P-22 – Estudiante (UI real)
- Hero "Asistencia global 0 % · 0 de 1 sesiones" y tarjeta de DEMO-IS1 con los mismos valores que `GET /me/resumen-asistencia`. Las otras 2 asignaturas dicen "Aún no hay sesiones procesadas" (sin "0 %").
- Detalle: el registro muestra la **explicación** idéntica a la API ("Estado ajustado manualmente… Cálculo automático: Presente…") y la **marca de ajuste manual**.
- Pestaña Asistencia con filtro por asignatura (1 de 1) y perfil con "Sesiones procesadas 1 · Asistencia global 0 %".
- **Cerrar sesión:** el token anterior da **200 antes y 401 después** (la prueba lee el token del estado de la app y solo imprime el código).

## Exportación CSV (P-22)
- **Real:** descarga con Dio y el interceptor de sesión, nombre desde `Content-Disposition`, guardado en el directorio de la app del dispositivo (`SalidaArchivosDispositivo.guardar`) y lectura del archivo desde la propia prueba.
- **Simulado:** solo la hoja de compartir del sistema (`salidaArchivosProvider` con una salida que delega `guardar` en la real y cuenta las llamadas a `compartir`: 3). No se abrió el selector de Android.
- La prueba borró los 3 archivos al final.

| CSV | Archivo | Existe | BOM | CRLF | Filas | Igual byte a byte a la API |
|---|---|---|---|---|---|---|
| Asignatura (con rango) | `asistencia-asignatura-2846.csv` | sí | sí | sí | 5 | sí (con y sin rango) |
| Sesión | `asistencia-sesion-12994-20261117.csv` | sí | sí | sí | 5 | sí |
| Historial est. 1 | `historial-asistencia-estudiante-1.csv` | sí | sí | sí | 1 | sí |

Los encabezados coinciden con el contrato; no hay correos ni motivos de ajuste (se buscó `@` y la palabra "Constancia"); el contenido coincide con el JSON de la API (porcentajes, P, J y minutos por estudiante) y con la base (estado y minutos de las 5 filas, 0 diferencias).

## Seguridad por API
| Caso | Esperado | Obtenido |
|---|---|---|
| Estudiante: crear sesión, procesar, reporte de asignatura, reporte CSV e historial | 403 | 403 en los 5 |
| docente01 (ajeno): ver, ver asistencia e iniciar la sesión `[QA]` | 404 | 404 en los 3 |
| Anónimo en la sesión | 401 | 401 |
| Token tras `logout` | 401 | 401 |

## Observaciones (no son defectos)
- **O13-1 (info/UX):** la tarjeta del Estudiante muestra "0 % En riesgo" con una justificación aprobada; la API trae el porcentaje "con justificados" (100 %) pero la app no lo muestra. Propuesta opcional: mostrarlo como línea secundaria.
- **O13-2 (info):** los CSV traen los encabezados entre comillas (`"NumeroCuenta",…`). El contrato lista los nombres sin comillas, aunque dice que los textos van siempre entre comillas. Es RFC 4180 válido y Excel lo abre bien. Propuesta: aclararlo en el contrato.
- **O13-3 (info):** las pruebas escriben en `AulaCheckDB` y dependen de la limpieza posterior. El script es `.tools/qa-f11-limpieza.sql` (se usó con `Desde=20261115`).

## Integridad
- Limpieza transaccional (1 ajuste, 5 asistencias, 5 participaciones, 10 eventos, 1 reunión, 5 auditorías, 1 sesión `[QA]`, 7 tokens revocados).
- Huella `database/verificacion/huella-datos.sql`: **idéntica** a `.tools/huella-datos-antes-fase13.txt`.
- Intactos: 2 sesiones demo, 26 eventos, 12 participaciones, 33 matrículas, 11 usuarios; 0 tokens revocados; parámetros de DEMO-IS1 en 10/75.
- API (5250) y `emulator-5556` **siguen encendidos**, como se pidió.

Registros: `.tools/qa-f13-fase13_*.txt`, `qa-f13-host-1.txt`, `qa-f13-verif-out.txt`, `qa-f13-huella-final.txt`, `qa-f13-limpieza.txt`.
