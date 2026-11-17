# Guion de demostración de AulaCheck

Pasos exactos para presentar AulaCheck en el emulador. Duración de la presentación: unos **12 minutos**; la preparación, **25 minutos antes**.

> **Aviso para la presentación:** Canvas y Zoom son **simulados** (la app lo indica con el distintivo "Datos simulados"). No existe ninguna integración real. Dilo al inicio.

## 1. Preparación (25 minutos antes)

**Requisitos:** SQL Server en ejecución (servicio `MSSQLSERVER`), al menos **2 GB de RAM libres** (cierra programas pesados) y estar en `C:\Proyectos\AulaCheck`.

Abre **dos terminales de PowerShell** en esa carpeta.

**Terminal 1: deja todo listo** (API en el puerto 5250, emulador exclusivo `AulaCheck_API36` en el 5556, app instalada y abierta en el login):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\demo-iniciar.ps1
```

**Terminal 2: prepara una clase ya procesada** (tarda unos **22 minutos**: la asistencia solo se procesa 15 minutos después de terminar la clase, regla del sistema). Crea la clase "[DEMO] Clase de demostracion" en la asignatura DEMO-IS1 con datos simulados de Zoom:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\preparar-demo.ps1
```

Cuando termine dirá **"LISTO: la clase de demostracion esta procesada"** (sin tildes, el script usa ASCII) y mostrará el resumen (3 presentes, 1 tarde y 1 ausente, 80 %).

**Lista de comprobación:**
- [ ] `http://localhost:5250/health` responde 200.
- [ ] El emulador muestra la pantalla de login de AulaCheck.
- [ ] `preparar-demo.ps1` terminó con "LISTO".

La contraseña de todos los usuarios demo está en [database/seed/README.md](../database/seed/README.md). No la muestres en pantalla.

## 2. Usuarios de demostración

| Rol | Correo | Qué ve |
|---|---|---|
| Administrador | `admin@demo.aulacheck.test` | Panel general, todas las asignaturas, Canvas, parámetros |
| Docente | `docente02@demo.aulacheck.test` | DEMO-IS1 y DEMO-RED |
| Docente | `docente01@demo.aulacheck.test` | DEMO-PM1 y DEMO-BD1 |
| Estudiante | `estudiante01@demo.aulacheck.test` | PM1, BD1 e IS1 (con la clase procesada) |

Estudiantes con cuenta: `estudiante01` a `estudiante08`. Los demás estudiantes (importados de Canvas) no tienen cuenta.

## 3. Presentación (≈ 12 minutos)

### 3.1 Administrador (2 min)
1. Inicia sesión como `admin@demo.aulacheck.test`.
2. **Inicio:** tarjeta azul "Sesiones hoy"; asignaturas (4), estudiantes (15) y usuarios (11); la última sincronización de Canvas (simulada, **Exitosa**).
3. Toca **Asignaturas**, abre una y revisa la pestaña **Parámetros** (tolerancia y % mínimo; el Administrador puede editarlos, el Docente solo los ve).
4. **Perfil → Cerrar sesión.**

### 3.2 Docente (6 min)
1. Inicia sesión como `docente02@demo.aulacheck.test`. **Inicio:** sus asignaturas, "Crear sesión" y "Sesiones recientes" con el **80 %** de la clase procesada.
2. **Clase ya procesada:** abre "[DEMO] Clase de demostracion":
   - estado **Procesada**, cronómetro con la duración real y la **dona** (80 %, "4 de 5");
   - pestañas **Participantes**, **No identificados**, **Línea de tiempo** y **Auditoría**;
   - **Ajuste manual** → elige al estudiante con estado **Ausente** (no al que usarás en 3.3) → cámbialo a **Justificado** con un motivo → queda registrado en el historial → **Recalcular** conserva el ajuste.
3. **Dashboard** de la asignatura (pestaña Dashboard): sesiones procesadas, asistencia general, estudiantes en riesgo, barras por sesión y dona por estado.
4. **Reportes:** tabla por estudiante, filtro de fechas y "Solo en riesgo" → toca un estudiante para ver su **historial** → **Exportar CSV**: se descarga y se abre la hoja de compartir de Android (puedes cancelarla). El CSV no incluye correos ni los motivos de los ajustes.
5. **Sesión en vivo (opcional, 2 min):** "Crear sesión" (fecha de hoy, que empiece en unos 10 minutos, duración 60) → **Crear reunión simulada** → **Iniciar** (se ve el cronómetro) → **Ejecutar escenario** → "llegada-tarde" → mira participaciones → **Finalizar** → **Vista previa de asistencia** (aparece la dona sin guardar). Explica que **procesar** exige esperar 15 minutos para recibir eventos tardíos, y que por eso se preparó la clase del paso 2.

### 3.3 Estudiante (2 min)
1. Cierra sesión e ingresa como `estudiante01@demo.aulacheck.test`.
2. **Inicio:** tarjeta azul **Asistencia global**, "Mis clases" y "Mi asistencia" por asignatura (DEMO-IS1 con su %, barra de progreso y conteos; BD1 y PM1 dicen "Aún no hay sesiones procesadas").
3. Toca **DEMO-IS1**: su registro con la **explicación** de por qué es Presente/Tarde/Ausente.
4. Pestaña **Asistencia** (filtro por asignatura) y **Perfil** (su % global).
5. El estudiante **no puede** crear sesiones ni ver reportes de gestión (la API responde 403).

### 3.4 Cierre (1 min)
Arquitectura: **Flutter** (Android) ↔ **API ASP.NET Core** con **JWT y roles** ↔ **SQL Server**. Los simuladores de Canvas y Zoom se conectan solo mediante interfaces (`ICanvasProvider`, `IMeetingEventSource`). Calidad: **2060** pruebas de backend y **323** de Flutter, más pruebas en el emulador con la API real.

## 4. Después de la presentación

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\limpiar-demo.ps1        # borra la clase de demostración (conserva los datos originales)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\demo-detener.ps1        # apaga la API y el emulador de AulaCheck
```

`limpiar-demo.ps1 -WhatIf` solo muestra qué borraría. **Ejecuta la limpieza antes de correr las pruebas de base de datos**: esperan los datos originales (2 sesiones).

## 5. Si algo falla

| Síntoma | Qué hacer |
|---|---|
| La app dice "No se pudo conectar" | Comprueba `http://localhost:5250/health`; si no responde, vuelve a ejecutar `scripts\demo-iniciar.ps1` |
| "Su sesión ha finalizado" | El token dura 60 minutos: inicia sesión de nuevo |
| "Demasiados intentos" al iniciar sesión | 5 fallos bloquean la cuenta 15 minutos; usa otro usuario demo o espera |
| El emulador va lento o la API tarda | Poca RAM libre (< 1 GB): cierra programas y vuelve a intentar |
| El puerto 5250 está ocupado | Algo más lo usa; `scripts\demo-detener.ps1` apaga la API de AulaCheck |
| `preparar-demo.ps1` dice "Ya existe una sesión" | Ejecuta primero `scripts\limpiar-demo.ps1` |
| El login muestra otro usuario o datos viejos | `scripts\demo-iniciar.ps1` borra los datos de la app y la abre limpia |
| La app se queda en el logo de Flutter o aparece "AulaCheck isn't responding" | Está instalado el APK de las pruebas automáticas (esas pruebas sobrescriben `app-debug.apk`). Ejecuta `scripts\demo-iniciar.ps1`: compila e instala siempre la app normal |

## 6. Límites conocidos (decláralos si preguntan)
- Canvas y Zoom son **simulados**.
- La app que se instala es de **depuración** y solo habla con la API local del emulador (`10.0.2.2`); la versión de lanzamiento exigiría HTTPS.
- El token dura 60 minutos (sin refresh token) y varios estudiantes importados no tienen cuenta (ver [pendientes](pendientes.md), P-02 y P-03).
- Un estudiante con una falta **justificada** puede verse "0 % · En riesgo": el % de asistencia no cuenta las justificaciones (decisión del contrato; el % con justificaciones lo ve el docente en el reporte). Por eso conviene justificar a un estudiante distinto del que se muestra en la vista del estudiante.
- El **bloqueo de cuenta por intentos** permite deducir si un correo existe (pendiente P-01, con propuesta de mitigación lista).
