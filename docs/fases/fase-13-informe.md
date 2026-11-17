# Fase 13 – QA integral y cierre (informe)

**Fecha:** 16/17-nov-2026 · **Estado:** completada · **QA:** [fase-13-resultados](../qa/fase-13-resultados.md) · **Guion:** [guion-demo.md](../guion-demo.md) · **Pendientes:** [pendientes.md](../pendientes.md)

Sin cambios de código de producción ni de diseño: la fase fue de verificación, documentación y herramientas de demostración. No se encontraron defectos.

## Pruebas finales
| Prueba | Resultado |
|---|---|
| Backend completo (unitarias, base de datos e integración) | **2060/2060** (192 s) |
| Flutter (widgets) | **323/323**, `flutter analyze` sin avisos (última ejecución en el cierre del rediseño; sin cambios de código desde entonces) |
| QA integral en el emulador exclusivo con la API real (5 pruebas, `integration_test`) | **Aprobadas** |
| Verificación de los scripts de demostración (`demo-detener`, `demo-iniciar`, `preparar-demo`, `limpiar-demo`) | Aprobada (clase procesada: 3 presentes, 1 tarde, 1 ausente, 80 %) |

## QA integral (Administrador, Docente y Estudiante)
- **Flujo real:** docente crea sesión, reunión simulada y escenario de Zoom → finaliza → (tras 15 min) el Administrador procesa con la confirmación de sesión corta, ajusta a Justificado y recalcula → dashboard y reportes del docente → vista del estudiante.
- **Coherencia (app = API = base):** conteos del Administrador (4 asignaturas, 15 estudiantes, 11 usuarios, 1 sesión hoy), estudiantes del docente (14), porcentajes y conteos del estudiante, minutos conectados (1,04) y % de conexión (89,53), y el dashboard (1 sesión, 20 %, 4 en riesgo). Sin diferencias.
- **P-22 (resuelto):** el estudiante ve en la app exactamente lo que devuelve la API (tarjeta global, tarjeta de asignatura, explicación, marca de ajuste manual, pestaña Asistencia y perfil). Tras cerrar sesión, su token anterior da 401.
- **Exportación CSV:** descarga y guardado reales en el emulador; solo la hoja de compartir del sistema fue simulada. Los 3 archivos tienen BOM, CRLF, los encabezados del contrato, no traen correos ni motivos de ajuste y son idénticos byte a byte a lo que devuelve la API.
- **Seguridad:** el Estudiante recibe 403 en gestión, un docente ajeno 404 y un token revocado 401.

## Hallazgos
- **Defectos:** ninguno.
- **O13-1 (→ P-25):** la tarjeta del estudiante puede mostrar "0 % · En riesgo" si su falta fue justificada (decisión del contrato). Se evita en la demostración justificando a otro estudiante (guion).
- **O13-2:** los encabezados del CSV van entre comillas (RFC 4180); se aclaró en el contrato.
- **Incidente de la verificación (→ P-26):** la app se quedó en el logo de Flutter ("AulaCheck isn't responding") al instalar con `demo-iniciar`. La causa no era la app: las pruebas `integration_test` sobrescriben `app-debug.apk` con un APK de prueba que espera al probador. `demo-iniciar` ahora compila siempre la app normal; verificado (arranca al login en 15 s, sin ANR).
- **Corrección documental:** la Fase 8 decía 7 migraciones; son 6.

## Pendientes
Clasificación completa en [pendientes.md](../pendientes.md):
- **Bloqueantes:** ninguno.
- **Importantes (decisión del usuario o recomendación):** P-01 (enumeración de cuentas), P-02 (refresh token), P-03 (estudiantes sin cuenta), P-16 (decisiones de la Fase 9), P-18 (paquetes del SDK) y P-20 (sesión de duración normal en el emulador).
- **Mejoras futuras:** el resto (P-05, P-07, P-08, P-10 a P-15, P-17, P-21, P-23 a P-25).

## Integridad y aislamiento
- **AulaCheckDB:** la huella final es **idéntica** a la del inicio de la fase. Datos originales intactos: 2 sesiones, 26 eventos, 12 participaciones, 33 matrículas, 11 usuarios y parámetros 10/75; 0 asistencias, 0 tokens revocados y 0 datos de prueba o de demostración.
- **PRUEBAS:** 6 filas, sin cambios. **SQL Server:** sin cambios. **Estado global:** las 13 comprobaciones sin cambios.
- Otros proyectos y el emulador del usuario (`Pixel_8_Pro`, 5554): sin cambios.

## Herramientas de demostración
- `scripts\demo-iniciar.ps1`: API + emulador exclusivo + app limpia en el login.
- `scripts\preparar-demo.ps1`: clase procesada con datos simulados (~22 min).
- `scripts\limpiar-demo.ps1` (`-WhatIf` disponible) y `scripts\demo-detener.ps1`.
- Pasos exactos: [guion-demo.md](../guion-demo.md).
