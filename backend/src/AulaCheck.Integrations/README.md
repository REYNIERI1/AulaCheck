# AulaCheck.Integrations

Implementaciones de las fuentes de datos externas de AulaCheck.

**Hoy solo hay simuladores.** No existe ninguna integración real con Canvas ni con Zoom, y este proyecto no se conecta a ningún servicio externo.
Los datos simulados se marcan con `Fuente = "CanvasSimulator"` / `"ZoomSimulator"`.

Dependencias: solo `AulaCheck.Application` (puertos). **No** depende de `AulaCheck.Infrastructure`.

## Simulador de Canvas (Fase 5): `Canvas/SimulatedCanvasProvider`
- Implementa `ICanvasProvider` (`Proveedor = "CanvasSimulator"`). Se registra como singleton en `AddIntegrations`.
- Lee archivos JSON **ficticios** con formato "tipo Canvas": `<RutaDatos>/<periodo>/manifest.json`, `courses.json`, `users.json` y `enrollments.json`.
  - Formato y mapeo al puerto neutral: [`simulators/data/canvas/README.md`](../../../simulators/data/canvas/README.md).
  - Los DTOs tipo Canvas son internos (`CanvasSimulatorDtos.cs`). El motor de sincronización solo ve los tipos neutrales.
- **Sin reglas de negocio:** no valida totales, duplicados, referencias ni que el periodo coincida. Eso lo hace el motor (Application).
- Lanza `ProveedorExternoException` con un mensaje genérico en estos casos:
  - el periodo tiene caracteres no permitidos;
  - no existe la carpeta de datos o la del periodo;
  - falta un archivo o supera los 10 MB;
  - el JSON está roto o el tipo de algún campo es incorrecto;
  - falta un campo obligatorio;
  - el `enrollment_state` es desconocido (se admiten `active`, `inactive` y `deleted`);
  - el manifest no declara `simulado: true` y `proveedor: "CanvasSimulator"`.
  
  El motor lo registra como `LECTURA_FALLIDA` y la sincronización queda `Fallida`, sin cambios.
- Mensajes seguros: solo incluyen el nombre del archivo, el número de elemento o de línea y el nombre del campo. Nunca incluyen rutas absolutas, correos ni números de cuenta. Tampoco se adjunta la excepción interna, porque los mensajes de E/S llevan rutas.
- `generadoEnUtc` se convierte a `DateTime` con `Kind = Utc`. Si la fecha no trae zona horaria, se interpreta como UTC.

### Configuración: `Integrations:Canvas:RutaDatos`
| Valor | Resolución |
|---|---|
| Relativo (por defecto `simulators/data/canvas`) | Se prueba contra `ContentRootPath` (en la API, `backend/src/AulaCheck.Api`) y luego contra sus carpetas superiores, hasta la raíz del repositorio (la primera carpeta con `.git`), con un máximo de 8 niveles. Nunca se busca fuera del repositorio. |
| Absoluto | Se usa tal cual. |

- **Escenarios de QA:** `"RutaDatos": "simulators/data/canvas/escenarios/<nombre>"` (por ejemplo `escenarios/retiro-masivo`) y se sincroniza el periodo `2026-III`.
- **Seguridad de la ruta:** el periodo solo admite `[A-Za-z0-9-]`, con un máximo de 20 caracteres. Además, la carpeta final se normaliza con `Path.GetFullPath` y debe quedar **dentro** de la raíz de datos. Los nombres de archivo son fijos.
- **Al arrancar:** la comprobación `CanvasSimulatorStartupCheck` no bloquea el arranque.
  - Si no encuentra la carpeta, registra una **advertencia** con el valor configurado, y la API arranca igual.
  - La carpeta se vuelve a resolver en cada sincronización. Si sigue faltando, esa sincronización falla con `LECTURA_FALLIDA`.
  - Motivo: la sincronización es una función administrativa ocasional. Un dato de simulador ausente no debe impedir el login, la gestión académica ni las pruebas de integración, que no dependen de esos archivos. El fallo queda registrado en la bitácora de sincronizaciones.

## Simulador de Zoom
`IMeetingEventSource` y su simulador (`ZoomSimulator`) llegarán en una fase futura.
