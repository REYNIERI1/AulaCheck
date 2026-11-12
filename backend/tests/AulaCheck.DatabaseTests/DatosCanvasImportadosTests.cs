using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// Fase 5: la detección del estado de los datos demo (<see cref="DatosCanvasImportados"/>) en sus dos ramas. La rama
/// "sembrado" se prueba también con la base ya sincronizada: dentro de la transacción de la prueba (que siempre se
/// revierte) se quitan los datos importados. Nunca se confirma ningún cambio sobre los datos reales.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class DatosCanvasImportadosTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    [Fact]
    public void Detectar_ReconoceElEstadoActual_YLosImportadosEstanVinculadosACanvasSimulator()
    {
        var estado = DatosCanvasImportados.Detectar(Db);
        var vinculos = Db.VinculosExternos.AsNoTracking().Count(v => v.Proveedor == DatosCanvasImportados.Proveedor);
        Assert.Equal(estado == EstadoDatosDemo.Sembrado ? 13 : 30, vinculos);
    }

    [Fact]
    public void Detectar_SinLosImportados_DaSembrado_ConLosConteosDeLaSiembra()
    {
        if (DatosCanvasImportados.Detectar(Db) == EstadoDatosDemo.Sincronizado2026III)
        {
            // Solo dentro de esta transacción (rollback al terminar la prueba).
            var estudiantes = Db.Estudiantes.Where(e => DatosCanvasImportados.CuentasImportadas.Contains(e.NumeroCuenta)).Select(e => e.Id).ToList();
            var asignatura = Db.Asignaturas.Where(a => a.Codigo == DatosCanvasImportados.CodigoImportado).Select(a => a.Id).Single();
            var matriculas = Db.VinculosExternos.Where(v => v.Proveedor == DatosCanvasImportados.Proveedor && v.TipoEntidad == TipoEntidadExterna.Matricula).Select(v => v.EntidadId).ToList();
            Db.VinculosExternos.Where(v => v.Proveedor == DatosCanvasImportados.Proveedor && v.TipoEntidad == TipoEntidadExterna.Matricula).ExecuteDelete();
            Db.Matriculas.Where(m => matriculas.Contains(m.Id)).ExecuteDelete();
            Db.VinculosExternos.Where(v => v.Proveedor == DatosCanvasImportados.Proveedor
                && ((v.TipoEntidad == TipoEntidadExterna.Estudiante && estudiantes.Contains(v.EntidadId)) || (v.TipoEntidad == TipoEntidadExterna.Asignatura && v.EntidadId == asignatura))).ExecuteDelete();
            Db.Estudiantes.Where(e => estudiantes.Contains(e.Id)).ExecuteDelete();
            Db.Asignaturas.Where(a => a.Id == asignatura).ExecuteDelete();
        }

        Assert.Equal(EstadoDatosDemo.Sembrado, DatosCanvasImportados.Detectar(Db));
        Assert.Equal((10, 3, 22, 13, 2), (
            Db.Estudiantes.Count(), Db.Asignaturas.Count(), Db.Matriculas.Count(),
            Db.VinculosExternos.Count(), Db.Estudiantes.Count(e => e.UsuarioId == null)));
    }

    [Fact]
    public void Detectar_ImportadosIncompletos_SeRechaza()
    {
        if (DatosCanvasImportados.Detectar(Db) == EstadoDatosDemo.Sembrado)
        {
            return; // Solo aplica con la base sincronizada.
        }

        // Un estudiante importado sin su vínculo CanvasSimulator ya no se considera identificado como simulado.
        var id = Db.Estudiantes.Where(e => e.NumeroCuenta == DatosCanvasImportados.CuentasImportadas[0]).Select(e => e.Id).Single();
        Db.VinculosExternos.Where(v => v.TipoEntidad == TipoEntidadExterna.Estudiante && v.EntidadId == id).ExecuteDelete();
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => DatosCanvasImportados.Detectar(Db));
    }
}
