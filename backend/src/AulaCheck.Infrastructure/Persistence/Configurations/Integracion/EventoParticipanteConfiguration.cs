using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Integracion;

/// <summary>Tabla <c>integracion.EventosParticipante</c> (eventos crudos del proveedor; hoy, ZoomSimulator).</summary>
internal sealed class EventoParticipanteConfiguration : IEntityTypeConfiguration<EventoParticipante>
{
    public void Configure(EntityTypeBuilder<EventoParticipante> builder)
    {
        builder.ToTable("EventosParticipante", Esquemas.Integracion, t =>
            t.HasCheckConstraint(
                "CK_EventosParticipante_TipoEvento",
                ConfiguracionComun.CheckEnum<TipoEventoParticipante>("TipoEvento")));

        builder.HasKey(e => e.Id).HasName("PK_EventosParticipante");
        builder.Property(e => e.Id).UseIdentityColumn(); // bigint

        builder.Property(e => e.IdParticipanteExterno).HasMaxLength(100).IsRequired();
        builder.Property(e => e.NombreMostrado).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Email).HasMaxLength(256);
        builder.Property(e => e.TipoEvento)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();
        builder.Property(e => e.OcurridoEnUtc).IsRequired();
        builder.Property(e => e.RecibidoEnUtc).HasDefaultValueSql(ConfiguracionComun.AhoraUtcSql);
        builder.Property(e => e.ClaveIdempotencia).HasMaxLength(200).IsRequired();
        builder.Property(e => e.ProcesadoEnUtc);

        // Cascada: el evento crudo depende totalmente de la reunión.
        builder.HasOne(e => e.ReunionVirtual)
            .WithMany(r => r.Eventos)
            .HasForeignKey(e => e.ReunionVirtualId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_EventosParticipante_ReunionesVirtuales_ReunionVirtualId");

        // Unidireccional y opcional: Estudiante (esquema academico) no conoce los eventos.
        builder.HasOne(e => e.Estudiante)
            .WithMany()
            .HasForeignKey(e => e.EstudianteId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_EventosParticipante_Estudiantes_EstudianteId");

        builder.HasIndex(e => e.ClaveIdempotencia)
            .IsUnique()
            .HasDatabaseName("UX_EventosParticipante_ClaveIdempotencia");
        builder.HasIndex(e => new { e.ReunionVirtualId, e.OcurridoEnUtc })
            .HasDatabaseName("IX_EventosParticipante_ReunionVirtualId_OcurridoEnUtc");
        builder.HasIndex(e => e.EstudianteId).HasDatabaseName("IX_EventosParticipante_EstudianteId");
    }
}
