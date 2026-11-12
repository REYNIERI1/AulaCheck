using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AulaCheck.DatabaseTests.Infraestructura;

/// <summary>
/// Base de las pruebas contra AulaCheckDB. Cada prueba recibe un DbContext nuevo con una transacción abierta
/// que NUNCA se confirma: en <see cref="Dispose()"/> se hace rollback (también si la prueba lanzó una excepción).
/// Después del rollback se comprueba que los conteos de las 15 tablas sean iguales a los iniciales.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public abstract class PruebaTransaccional : IDisposable
{
    /// <summary>Instante fijo para los datos de prueba.</summary>
    protected static readonly DateTime Base = new(2030, 1, 15, 14, 0, 0, DateTimeKind.Utc);

    private readonly AislamientoFixture _fixture;
    private readonly IDbContextTransaction _transaccion;
    private bool _disposed;

    protected PruebaTransaccional(AislamientoFixture fixture)
    {
        _fixture = fixture;
        Db = BaseDePruebas.CrearContexto();
        _transaccion = Db.Database.BeginTransaction();
    }

    /// <summary>Contexto de la prueba (dentro de la transacción).</summary>
    protected AulaCheckDbContext Db { get; }

    /// <summary>Sufijo único para valores de prueba.</summary>
    protected static string Unico() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>Id de una asignatura demo por código.</summary>
    protected int AsignaturaId(string codigo = "DEMO-PM1")
        => Db.Asignaturas.AsNoTracking().Where(a => a.Codigo == codigo).Select(a => a.Id).Single();

    /// <summary>Id de un estudiante demo por número de cuenta.</summary>
    protected int EstudianteId(string cuenta)
        => Db.Estudiantes.AsNoTracking().Where(e => e.NumeroCuenta == cuenta).Select(e => e.Id).Single();

    /// <summary>Id de la sesión demo Finalizada.</summary>
    protected int SesionFinalizadaId()
        => Db.SesionesClase.AsNoTracking().Where(s => s.Estado == EstadoSesion.Finalizada).Select(s => s.Id).Single();

    /// <summary>Crea (dentro de la transacción) una sesión de prueba en DEMO-PM1.</summary>
    protected SesionClase CrearSesionDePrueba()
    {
        var sesion = new SesionClase(AsignaturaId(), "[QA] Sesión de prueba " + Unico(), Base, Base.AddMinutes(90));
        Db.SesionesClase.Add(sesion);
        Db.SaveChanges();
        return sesion;
    }

    /// <summary>Crea (dentro de la transacción) una reunión simulada para la sesión indicada.</summary>
    protected ReunionVirtual CrearReunionDePrueba(int sesionClaseId)
    {
        var reunion = new ReunionVirtual(sesionClaseId, "ZoomSimulator", "SIM-ZOOM-QA-" + Unico(), Base);
        Db.ReunionesVirtuales.Add(reunion);
        Db.SaveChanges();
        return reunion;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed || !disposing)
        {
            return;
        }

        _disposed = true;
        try
        {
            _transaccion.Rollback();
        }
        finally
        {
            _transaccion.Dispose();
            Db.Dispose();
        }

        // Aislamiento por prueba: tras el rollback, AulaCheckDB debe quedar exactamente igual.
        var diferencias = BaseDePruebas.Diferencias(_fixture.ConteosIniciales, BaseDePruebas.LeerConteos());
        if (diferencias.Length > 0)
        {
            throw new InvalidOperationException($"La prueba dejó cambios en AulaCheckDB: {diferencias}");
        }
    }
}
