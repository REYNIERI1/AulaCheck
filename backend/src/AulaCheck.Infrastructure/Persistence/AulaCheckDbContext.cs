using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Entities.Seguridad;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Persistence;

/// <summary>
/// Contexto de EF Core de AulaCheck. Solo trabaja con la base <c>AulaCheckDB</c>
/// (ver <see cref="PersistenceServiceCollectionExtensions"/>).
/// El modelo se define en las clases de <c>Persistence/Configurations</c> (una por entidad).
/// </summary>
public class AulaCheckDbContext : DbContext
{
    /// <summary>Crea el contexto con las opciones registradas en DI.</summary>
    public AulaCheckDbContext(DbContextOptions<AulaCheckDbContext> options)
        : base(options)
    {
    }

    // Esquema seguridad
    public DbSet<Usuario> Usuarios => Set<Usuario>();

    public DbSet<TokenRevocado> TokensRevocados => Set<TokenRevocado>();

    // Esquema academico
    public DbSet<Docente> Docentes => Set<Docente>();

    public DbSet<Estudiante> Estudiantes => Set<Estudiante>();

    public DbSet<Asignatura> Asignaturas => Set<Asignatura>();

    public DbSet<Matricula> Matriculas => Set<Matricula>();

    public DbSet<SesionClase> SesionesClase => Set<SesionClase>();

    public DbSet<Participacion> Participaciones => Set<Participacion>();

    public DbSet<Asistencia> Asistencias => Set<Asistencia>();

    public DbSet<AjusteAsistencia> AjustesAsistencia => Set<AjusteAsistencia>();

    public DbSet<AuditoriaSesion> AuditoriaSesiones => Set<AuditoriaSesion>();

    // Esquema integracion (fuentes SIMULADAS: CanvasSimulator / ZoomSimulator)
    public DbSet<VinculoExterno> VinculosExternos => Set<VinculoExterno>();

    public DbSet<ReunionVirtual> ReunionesVirtuales => Set<ReunionVirtual>();

    public DbSet<EventoParticipante> EventosParticipante => Set<EventoParticipante>();

    public DbSet<Sincronizacion> Sincronizaciones => Set<Sincronizacion>();

    public DbSet<VinculoParticipante> VinculosParticipante => Set<VinculoParticipante>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AulaCheckDbContext).Assembly);
    }
}
