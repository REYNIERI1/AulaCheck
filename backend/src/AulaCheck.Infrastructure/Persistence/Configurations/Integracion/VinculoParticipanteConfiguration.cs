using AulaCheck.Domain.Entities.Integracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Integracion;

/// <summary>
/// Tabla <c>integracion.VinculosParticipante</c> (Fase 7): vinculación manual de un participante no identificado
/// de una reunión (hoy, de ZoomSimulator) con un estudiante. No se puede deshacer en esta fase.
/// </summary>
internal sealed class VinculoParticipanteConfiguration : IEntityTypeConfiguration<VinculoParticipante>
{
    public void Configure(EntityTypeBuilder<VinculoParticipante> builder)
    {
        builder.ToTable("VinculosParticipante", Esquemas.Integracion);

        builder.HasKey(v => v.Id).HasName("PK_VinculosParticipante");
        builder.Property(v => v.Id).UseIdentityColumn();

        builder.Property(v => v.IdParticipanteExterno)
            .HasMaxLength(VinculoParticipante.IdParticipanteLongitudMaxima)
            .IsRequired();

        // La fija el servidor (TimeProvider); sin DEFAULT, como en la auditoría.
        builder.Property(v => v.FechaUtc).IsRequired();

        // Todas NO ACTION y unidireccionales (sin colecciones inversas).
        builder.HasOne(v => v.ReunionVirtual)
            .WithMany()
            .HasForeignKey(v => v.ReunionVirtualId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_VinculosParticipante_ReunionesVirtuales_ReunionVirtualId");

        builder.HasOne(v => v.Estudiante)
            .WithMany()
            .HasForeignKey(v => v.EstudianteId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_VinculosParticipante_Estudiantes_EstudianteId");

        builder.HasOne(v => v.Usuario)
            .WithMany()
            .HasForeignKey(v => v.UsuarioId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_VinculosParticipante_Usuarios_UsuarioId");

        // Un participante de una reunión se vincula una sola vez. También sirve a la FK de ReunionVirtualId.
        builder.HasIndex(v => new { v.ReunionVirtualId, v.IdParticipanteExterno })
            .IsUnique()
            .HasDatabaseName("UX_VinculosParticipante_Reunion_Participante");

        // Sirven a las FK de EstudianteId y UsuarioId.
        builder.HasIndex(v => v.EstudianteId).HasDatabaseName("IX_VinculosParticipante_EstudianteId");
        builder.HasIndex(v => v.UsuarioId).HasDatabaseName("IX_VinculosParticipante_UsuarioId");
    }
}
