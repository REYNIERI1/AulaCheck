using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests.Infraestructura;

/// <summary>Estados válidos de AulaCheckDB para las pruebas de base de datos.</summary>
public enum EstadoDatosDemo
{
    /// <summary>Solo los datos de DemoDataSeeder.</summary>
    Sembrado,

    /// <summary>Datos sembrados más la sincronización real del periodo 2026-III con el SIMULADOR de Canvas (Fase 5).</summary>
    Sincronizado2026III,
}

/// <summary>
/// Fase 5: separa los datos de la siembra de los importados por la sincronización con el simulador de Canvas y comprueba
/// que los importados estén identificados como simulados por su vínculo <c>CanvasSimulator</c>. La siembra se reconoce
/// por sus claves naturales (no por Id): cuentas <c>DEMO-0001…0010</c> y asignaturas <c>DEMO-PM1</c>, <c>DEMO-BD1</c>,
/// <c>DEMO-RED</c>.
/// </summary>
public static class DatosCanvasImportados
{
    public const string Proveedor = "CanvasSimulator";

    public static readonly string[] CuentasSembradas = Enumerable.Range(1, 10).Select(i => $"DEMO-{i:0000}").ToArray();
    public static readonly string[] CodigosSembrados = ["DEMO-PM1", "DEMO-BD1", "DEMO-RED"];
    public static readonly string[] CuentasImportadas = Enumerable.Range(1001, 5).Select(i => $"DEMO-{i}").ToArray();
    public const string CodigoImportado = "DEMO-IS1";
    public const int MatriculasImportadas = 11;

    /// <summary>Detecta el estado y, si está sincronizado, exige que los datos importados estén completos y vinculados.</summary>
    public static EstadoDatosDemo Detectar(AulaCheckDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var importadas = db.Asignaturas.AsNoTracking().Where(a => !CodigosSembrados.Contains(a.Codigo)).Select(a => new { a.Id, a.Codigo }).ToList();
        var importados = db.Estudiantes.AsNoTracking().Where(e => !CuentasSembradas.Contains(e.NumeroCuenta)).Select(e => new { e.Id, e.NumeroCuenta, e.UsuarioId }).ToList();
        var vinculosMatricula = db.VinculosExternos.AsNoTracking().Count(v => v.Proveedor == Proveedor && v.TipoEntidad == TipoEntidadExterna.Matricula);

        if (importadas.Count == 0 && importados.Count == 0 && vinculosMatricula == 0)
        {
            return EstadoDatosDemo.Sembrado;
        }

        // Sincronizado: exactamente lo que importa 2026-III, y todo identificado por su vínculo CanvasSimulator.
        Assert.Equal(CodigoImportado, Assert.Single(importadas).Codigo);
        Assert.Equal(CuentasImportadas, importados.Select(e => e.NumeroCuenta).Order(StringComparer.Ordinal));
        Assert.All(importados, e => Assert.Null(e.UsuarioId));
        Assert.Equal(MatriculasImportadas, vinculosMatricula);

        var asignaturaId = importadas[0].Id;
        Assert.Equal(1, db.VinculosExternos.AsNoTracking().Count(v => v.Proveedor == Proveedor && v.TipoEntidad == TipoEntidadExterna.Asignatura && v.EntidadId == asignaturaId && v.IdExterno.StartsWith("SIM-CANVAS-COURSE-")));
        foreach (var e in importados)
        {
            Assert.Equal(1, db.VinculosExternos.AsNoTracking().Count(v => v.Proveedor == Proveedor && v.TipoEntidad == TipoEntidadExterna.Estudiante && v.EntidadId == e.Id && v.IdExterno.StartsWith("SIM-CANVAS-USER-")));
        }

        // Cada vínculo Matricula apunta a una matrícula existente con una asignatura o un estudiante importados, o a un
        // par demo nuevo (las 22 demo son manuales y nunca tienen vínculo Matricula).
        var idsImportados = importados.Select(e => e.Id).ToHashSet();
        var matriculasVinculadas = (from v in db.VinculosExternos.AsNoTracking()
                                    where v.Proveedor == Proveedor && v.TipoEntidad == TipoEntidadExterna.Matricula
                                    join m in db.Matriculas.AsNoTracking() on v.EntidadId equals m.Id
                                    select new { m.AsignaturaId, m.EstudianteId, v.IdExterno }).ToList();
        Assert.Equal(MatriculasImportadas, matriculasVinculadas.Count);
        Assert.All(matriculasVinculadas, m =>
        {
            Assert.StartsWith("SIM-CANVAS-ENR-", m.IdExterno, StringComparison.Ordinal);
            Assert.True(m.AsignaturaId == asignaturaId || idsImportados.Contains(m.EstudianteId), $"La matrícula vinculada {m.IdExterno} no corresponde a datos importados.");
        });

        Assert.True(db.Sincronizaciones.AsNoTracking().Any(s => s.Proveedor == Proveedor && s.Resultado == ResultadoSincronizacion.Exitosa),
            "Hay datos importados de Canvas, pero ninguna sincronización Exitosa en la bitácora.");
        return EstadoDatosDemo.Sincronizado2026III;
    }
}
