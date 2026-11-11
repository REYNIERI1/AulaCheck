using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.AjustesAsistencia</c> (auditoría de los cambios manuales).</summary>
internal sealed class AjusteAsistenciaConfiguration : IEntityTypeConfiguration<AjusteAsistencia>
{
    public void Configure(EntityTypeBuilder<AjusteAsistencia> builder)
    {
        builder.ToTable("AjustesAsistencia", Esquemas.Academico, t =>
        {
            t.HasCheckConstraint(
                "CK_AjustesAsistencia_EstadoAnterior",
                ConfiguracionComun.CheckEnum<EstadoAsistencia>("EstadoAnterior"));
            t.HasCheckConstraint(
                "CK_AjustesAsistencia_EstadoNuevo",
                ConfiguracionComun.CheckEnum<EstadoAsistencia>("EstadoNuevo"));
        });

        builder.HasKey(a => a.Id).HasName("PK_AjustesAsistencia");
        builder.Property(a => a.Id).UseIdentityColumn();

        builder.Property(a => a.EstadoAnterior)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();
        builder.Property(a => a.EstadoNuevo)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();
        builder.Property(a => a.Motivo).HasMaxLength(Asistencia.LongitudMaximaTexto).IsRequired();
        builder.Property(a => a.FechaUtc).IsRequired();

        // Cascada: la auditoría depende totalmente de la asistencia.
        builder.HasOne(a => a.Asistencia)
            .WithMany(s => s.Ajustes)
            .HasForeignKey(a => a.AsistenciaId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_AjustesAsistencia_Asistencias_AsistenciaId");

        // Unidireccional: Usuario no tiene colección de ajustes.
        builder.HasOne(a => a.Usuario)
            .WithMany()
            .HasForeignKey(a => a.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_AjustesAsistencia_Usuarios_UsuarioId");

        builder.HasIndex(a => a.AsistenciaId).HasDatabaseName("IX_AjustesAsistencia_AsistenciaId");
        builder.HasIndex(a => a.UsuarioId).HasDatabaseName("IX_AjustesAsistencia_UsuarioId");
    }
}
