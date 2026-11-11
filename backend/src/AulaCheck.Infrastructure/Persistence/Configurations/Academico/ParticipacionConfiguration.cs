using AulaCheck.Domain.Entities.Academico;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.Participaciones</c> (un intervalo de conexión; puede haber varios por estudiante).</summary>
internal sealed class ParticipacionConfiguration : IEntityTypeConfiguration<Participacion>
{
    public void Configure(EntityTypeBuilder<Participacion> builder)
    {
        builder.ToTable("Participaciones", Esquemas.Academico, t =>
            t.HasCheckConstraint("CK_Participaciones_SalidaUtc", "[SalidaUtc] IS NULL OR [SalidaUtc] >= [EntradaUtc]"));

        builder.HasKey(p => p.Id).HasName("PK_Participaciones");
        builder.Property(p => p.Id).UseIdentityColumn(); // bigint

        builder.Property(p => p.EntradaUtc).IsRequired();
        builder.Property(p => p.SalidaUtc);
        builder.Ignore(p => p.SigueConectado);

        // Cascada: el intervalo depende totalmente de la sesión.
        builder.HasOne(p => p.SesionClase)
            .WithMany(s => s.Participaciones)
            .HasForeignKey(p => p.SesionClaseId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_Participaciones_SesionesClase_SesionClaseId");

        builder.HasOne(p => p.Estudiante)
            .WithMany(e => e.Participaciones)
            .HasForeignKey(p => p.EstudianteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Participaciones_Estudiantes_EstudianteId");

        builder.HasIndex(p => new { p.SesionClaseId, p.EstudianteId, p.EntradaUtc })
            .IsUnique()
            .HasDatabaseName("UX_Participaciones_SesionClaseId_EstudianteId_EntradaUtc");
        builder.HasIndex(p => p.EstudianteId).HasDatabaseName("IX_Participaciones_EstudianteId");
    }
}
