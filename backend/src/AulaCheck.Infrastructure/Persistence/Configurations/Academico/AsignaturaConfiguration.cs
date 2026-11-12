using AulaCheck.Domain.Entities.Academico;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.Asignaturas</c>.</summary>
internal sealed class AsignaturaConfiguration : IEntityTypeConfiguration<Asignatura>
{
    public void Configure(EntityTypeBuilder<Asignatura> builder)
    {
        builder.ToTable("Asignaturas", Esquemas.Academico, t =>
        {
            // Fase 6: parametros de asistencia predeterminados (se copian a cada sesion nueva).
            t.HasCheckConstraint(
                "CK_Asignaturas_ToleranciaMinutosPredeterminada",
                "[ToleranciaMinutosPredeterminada] BETWEEN 0 AND 60");
            t.HasCheckConstraint(
                "CK_Asignaturas_PorcentajeMinimoPredeterminado",
                "[PorcentajeMinimoPredeterminado] BETWEEN 0 AND 100");
        });

        builder.HasKey(a => a.Id).HasName("PK_Asignaturas");
        builder.Property(a => a.Id).UseIdentityColumn();

        builder.Property(a => a.Codigo).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Nombre).HasMaxLength(150).IsRequired();
        builder.Property(a => a.Seccion).HasMaxLength(10).IsRequired();
        builder.Property(a => a.Periodo).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Activa).HasDefaultValue(true).ValueGeneratedNever();

        // Fase 6. El DEFAULT rellena las filas existentes al agregar la columna (10 y 75). ValueGeneratedNever:
        // EF siempre envia el valor del dominio (un 0 no debe confundirse con "sin valor").
        builder.Property(a => a.ToleranciaMinutosPredeterminada)
            .HasDefaultValue(SesionClase.ToleranciaPorDefecto)
            .ValueGeneratedNever();
        builder.Property(a => a.PorcentajeMinimoPredeterminado)
            .HasPrecision(5, 2)
            .HasDefaultValue(SesionClase.PorcentajeMinimoPorDefecto)
            .ValueGeneratedNever();

        builder.HasOne(a => a.Docente)
            .WithMany(d => d.Asignaturas)
            .HasForeignKey(a => a.DocenteId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Asignaturas_Docentes_DocenteId");

        builder.HasIndex(a => new { a.Codigo, a.Seccion, a.Periodo })
            .IsUnique()
            .HasDatabaseName("UX_Asignaturas_Codigo_Seccion_Periodo");
        builder.HasIndex(a => a.DocenteId).HasDatabaseName("IX_Asignaturas_DocenteId");
    }
}
