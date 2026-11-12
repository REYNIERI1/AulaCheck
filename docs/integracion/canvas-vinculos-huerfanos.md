# Vínculos externos huérfanos de la sincronización simulada (CanvasSimulator)

> Todo es simulado: los vínculos apuntan a identificadores ficticios `SIM-CANVAS-…` de `CanvasSimulator`. **No existe ninguna integración real con Canvas.**
> Esta guía es para el **administrador u operador** de la base de desarrollo, no para la app Flutter.

Contrato: `docs/contrato-api.md`, sección "Fase 5" (código `VINCULO_INVALIDO`).
Observación de QA: O5-3 (`docs/qa/fase-5-resultados.md`).

## 1. El problema

`integracion.VinculosExternos` es una tabla **polimórfica** (`TipoEntidad` + `EntidadId`), **sin clave foránea** hacia `academico.Estudiantes` ni hacia `academico.Asignaturas`. Por eso, un vínculo puede quedar **huérfano**: apunta a un `EntidadId` que ya no existe.

### Cómo se produce
- **Borrado directo por SQL** de un estudiante o una asignatura que tenía vínculo (por ejemplo, desde SSMS).
- **Carrera** entre un `DELETE /api/estudiantes/{id}` (o `/api/asignaturas/{id}`) y una sincronización que vincula esa misma entidad al mismo tiempo. La API comprueba las dependencias y luego borra; al no haber clave foránea, la base no detecta el vínculo creado en medio.
- En el camino normal, la API **no** deja huérfanos: si la entidad ya tiene un vínculo externo, el `DELETE` responde **409**, y se sugiere desactivarla.

### Qué hace la sincronización
1. Busca primero por el vínculo (regla 2 o 3 del contrato).
2. Encuentra el vínculo, pero la entidad no existe. Entonces **omite** el elemento con el error `VINCULO_INVALIDO` (`entidad` = `Estudiante` o `Curso`).
3. Las inscripciones de ese estudiante o curso se cuentan en `omitidas`.
4. Como el vínculo sigue ahí, **todas las sincronizaciones siguientes repiten la omisión**. El motor no borra vínculos por su cuenta, a propósito: no adivina si el borrado fue intencional.

## 2. Diagnóstico

1. **En la API (Administrador):**
   - Consulte `GET /api/integraciones/canvas/sincronizaciones/{id}` de la última ejecución.
   - Busque en `errores` las entradas con `codigo` = `VINCULO_INVALIDO`. El `idExterno` (por ejemplo, `SIM-CANVAS-USER-3001` o `SIM-CANVAS-COURSE-1004`) identifica el vínculo afectado.
   - Si aparece en **varias ejecuciones seguidas**, no es un problema transitorio.
2. **En la base (solo lectura):**
   - Confirme que el vínculo existe y que su entidad no existe, con la consulta del paso 1 de la sección 3.
   - Si la consulta muestra que la entidad **sí existe**, **no** es un huérfano. No borre nada y reporte el caso.

Caso relacionado, distinto:
- Si se borra por SQL una **matrícula** administrada, su vínculo `Matricula` queda huérfano.
- Su inscripción activa se omite con `VINCULO_EXISTENTE` (`entidad` = `Inscripcion`).
- La recuperación es el mismo procedimiento, con `TipoEntidad = N'Matricula'` y la tabla `academico.Matriculas`.

## 3. Procedimiento manual de recuperación

**Alcance estricto:**
- solo la base **`AulaCheckDB`**;
- solo la tabla `integracion.VinculosExternos`;
- solo **una fila**: la del `IdExterno` afectado (proveedor `CanvasSimulator`), y solo si su entidad no existe;
- no se toca ningún dato académico ni ninguna otra base.

**Antes de empezar:**
- No ejecute el procedimiento mientras haya una sincronización `EnCurso`. Lo más seguro es hacerlo con la API detenida, o al menos sin sincronizar.
- Reemplace los valores de `@Tipo` e `@IdExterno` por los del diagnóstico. `@Tipo` es `Estudiante`, `Asignatura` o `Matricula`. Para un `idExterno` de `entidad` = `Curso`, use `Asignatura`.

### Paso 1. SELECT previo (solo lectura)

Ejecute este bloque completo, en un solo lote y sin `GO`:

```sql
USE AulaCheckDB;
IF DB_NAME() <> N'AulaCheckDB' THROW 50000, N'Base incorrecta: se esperaba AulaCheckDB.', 1;

DECLARE @Tipo      nvarchar(30)  = N'Estudiante';            -- Estudiante | Asignatura | Matricula
DECLARE @IdExterno nvarchar(100) = N'SIM-CANVAS-USER-3001';  -- idExterno del error VINCULO_INVALIDO

SELECT v.Id, v.Proveedor, v.TipoEntidad, v.EntidadId, v.IdExterno,
       CASE v.TipoEntidad
            WHEN N'Estudiante' THEN (SELECT COUNT(*) FROM academico.Estudiantes  e WHERE e.Id = v.EntidadId)
            WHEN N'Asignatura' THEN (SELECT COUNT(*) FROM academico.Asignaturas  a WHERE a.Id = v.EntidadId)
            WHEN N'Matricula'  THEN (SELECT COUNT(*) FROM academico.Matriculas   m WHERE m.Id = v.EntidadId)
       END AS EntidadExiste   -- 0 = huérfano
FROM integracion.VinculosExternos v
WHERE v.Proveedor = N'CanvasSimulator'
  AND v.TipoEntidad = @Tipo
  AND v.IdExterno = @IdExterno;
```

Continúe **solo** si el resultado es **exactamente una fila** con `EntidadExiste = 0`. Anote su `Id`.

### Paso 2. Borrado en una transacción

Ejecute este bloque completo, en un solo lote y con los mismos valores:
- el `DELETE` vuelve a comprobar que la entidad no existe;
- si no afecta exactamente 1 fila, revierte y no borra nada.

```sql
USE AulaCheckDB;
IF DB_NAME() <> N'AulaCheckDB' THROW 50000, N'Base incorrecta: se esperaba AulaCheckDB.', 1;
SET XACT_ABORT ON;

DECLARE @Tipo      nvarchar(30)  = N'Estudiante';
DECLARE @IdExterno nvarchar(100) = N'SIM-CANVAS-USER-3001';

BEGIN TRANSACTION;

DELETE v
FROM integracion.VinculosExternos v
WHERE v.Proveedor = N'CanvasSimulator'
  AND v.TipoEntidad = @Tipo
  AND v.IdExterno = @IdExterno
  AND NOT EXISTS (SELECT 1 FROM academico.Estudiantes e WHERE @Tipo = N'Estudiante' AND e.Id = v.EntidadId)
  AND NOT EXISTS (SELECT 1 FROM academico.Asignaturas a WHERE @Tipo = N'Asignatura' AND a.Id = v.EntidadId)
  AND NOT EXISTS (SELECT 1 FROM academico.Matriculas  m WHERE @Tipo = N'Matricula'  AND m.Id = v.EntidadId);

IF @@ROWCOUNT <> 1
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50001, N'Se esperaba borrar exactamente 1 vinculo huerfano. No se borro nada.', 1;
END;

-- Verificación: debe devolver 0 filas.
SELECT v.Id FROM integracion.VinculosExternos v
WHERE v.Proveedor = N'CanvasSimulator' AND v.TipoEntidad = @Tipo AND v.IdExterno = @IdExterno;

COMMIT TRANSACTION;
```

### Paso 3. Qué esperar en la siguiente sincronización

El elemento ya no tiene vínculo, así que se resuelve como uno nuevo (reglas 2, 3 y 5 del contrato):

| Tipo | Resultado esperado |
|---|---|
| Estudiante | Si existe un estudiante local con el mismo número de cuenta o correo, se **vincula** sin modificar sus datos (también puede dar `CONFLICTO_IDENTIDAD`). Si no existe, se **crea**, activo y sin usuario, con un vínculo nuevo. Sus inscripciones activas crean matrículas administradas. |
| Asignatura (curso) | Si existe una asignatura con el mismo código, sección y periodo, se **vincula**. Si no, se **crea**, solo si el docente existe (si no, `DOCENTE_NO_ENCONTRADO`). |
| Matrícula | La inscripción activa vuelve a crear una matrícula administrada. |

En todos los casos, el error `VINCULO_INVALIDO` de ese `idExterno` desaparece.

Si el borrado de la entidad fue **intencional** y no se quiere recuperarla, corrija el origen: quite el elemento de la instantánea simulada en `simulators/data/canvas/`. Si solo se quita el vínculo, la siguiente sincronización la vuelve a crear.

## 4. Lo que no se debe hacer
- No borrar vínculos por `EntidadId` ni con condiciones amplias (por ejemplo, todos los de un `TipoEntidad`): se perdería el rastro de entidades válidas, y la siguiente sincronización podría duplicarlas o dar conflictos.
- No ejecutar nada de esto contra una base distinta de `AulaCheckDB` (política de aislamiento, `CLAUDE.md` sección 1).
- No recrear a mano el estudiante o la asignatura **y además** dejar el vínculo huérfano: el vínculo seguiría apuntando al `Id` viejo.
