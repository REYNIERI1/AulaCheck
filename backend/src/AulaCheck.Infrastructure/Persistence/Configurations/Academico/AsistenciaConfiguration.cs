using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.Asistencias</c> (una por sesión y estudiante).</summary>
internal sealed class AsistenciaConfiguration : IEntityTypeConfiguration<Asistencia>
{
    public void Configure(EntityTypeBuilder<Asistencia> builder)
    {
        builder.ToTable("Asistencias", Esquemas.Academico, t =>
        {
            t.HasCheckConstraint("CK_Asistencias_Estado", ConfiguracionComun.CheckEnum<EstadoAsistencia>("Estado"));
            t.HasCheckConstraint("CK_Asistencias_MinutosConectado", "[MinutosConectado] >= 0");
            t.HasCheckConstraint("CK_Asistencias_PorcentajeConexion", "[PorcentajeConexion] BETWEEN 0 AND 100");
            t.HasCheckConstraint("CK_Asistencias_NumeroReconexiones", "[NumeroReconexiones] >= 0");
        });

        builder.HasKey(a => a.Id).HasName("PK_Asistencias");
        builder.Property(a => a.Id).UseIdentityColumn();

        builder.Property(a => a.Estado)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();
        builder.Property(a => a.PrimeraEntradaUtc);
        builder.Property(a => a.UltimaSalidaUtc);
        builder.Property(a => a.MinutosConectado).HasPrecision(7, 2);
        builder.Property(a => a.PorcentajeConexion).HasPrecision(5, 2);
        builder.Property(a => a.NumeroReconexiones);
        builder.Property(a => a.EsAjusteManual).HasDefaultValue(false).ValueGeneratedNever();
        builder.Property(a => a.Observacion).HasMaxLength(Asistencia.LongitudMaximaTexto);
        builder.Property(a => a.CalculadoEnUtc).IsRequired();

        builder.HasOne(a => a.SesionClase)
            .WithMany(s => s.Asistencias)
            .HasForeignKey(a => a.SesionClaseId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Asistencias_SesionesClase_SesionClaseId");

        builder.HasOne(a => a.Estudiante)
            .WithMany(e => e.Asistencias)
            .HasForeignKey(a => a.EstudianteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Asistencias_Estudiantes_EstudianteId");

        builder.HasIndex(a => new { a.SesionClaseId, a.EstudianteId })
            .IsUnique()
            .HasDatabaseName("UX_Asistencias_SesionClaseId_EstudianteId");
        builder.HasIndex(a => a.EstudianteId).HasDatabaseName("IX_Asistencias_EstudianteId");
    }
}
