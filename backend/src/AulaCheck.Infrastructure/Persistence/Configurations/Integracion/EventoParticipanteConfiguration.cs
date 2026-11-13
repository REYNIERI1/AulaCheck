using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Integracion;

/// <summary>Tabla <c>integracion.EventosParticipante</c> (eventos crudos del proveedor; hoy, ZoomSimulator).</summary>
internal sealed class EventoParticipanteConfiguration : IEntityTypeConfiguration<EventoParticipante>
{
    /// <summary>Conversión enum &lt;-&gt; código persistido (fuente única: <see cref="CodigosAnomaliaEvento"/>).</summary>
    private static readonly ValueConverter<AnomaliaEvento, string> AnomaliaAConverter = new(
        anomalia => CodigosAnomaliaEvento.ACodigo(anomalia),
        codigo => CodigosAnomaliaEvento.DesdeCodigo(codigo));

    public void Configure(EntityTypeBuilder<EventoParticipante> builder)
    {
        builder.ToTable("EventosParticipante", Esquemas.Integracion, t =>
        {
            t.HasCheckConstraint(
                "CK_EventosParticipante_TipoEvento",
                ConfiguracionComun.CheckEnum<TipoEventoParticipante>("TipoEvento"));

            // Fase 7 (D-02): enum estricto.
            t.HasCheckConstraint(
                "CK_EventosParticipante_Resultado",
                ConfiguracionComun.CheckEnum<ResultadoEvento>("Resultado"));

            // Fase 7: códigos MAYÚSCULAS_CON_GUION estrictos; NULL (sin anomalía) es válido.
            t.HasCheckConstraint(
                "CK_EventosParticipante_Anomalia",
                ConfiguracionComun.CheckValores("Anomalia", CodigosAnomaliaEvento.Todos));
        });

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

        // Fase 7. DEFAULT N'Aceptado': los eventos anteriores a la Fase 7 quedan aceptados al agregar la columna.
        // ValueGeneratedNever: EF siempre envía el valor del dominio (nunca 0), así que el DEFAULT no es un valor
        // generado por la base para las inserciones de la aplicación (evita la advertencia 20601 de centinela).
        builder.Property(e => e.Resultado)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .HasDefaultValue(ResultadoEvento.Aceptado)
            .ValueGeneratedNever()
            .IsRequired();

        // Fase 7. Se guarda el código (p. ej. INGRESO_REPETIDO), no el nombre del enum.
        builder.Property(e => e.Anomalia)
            .HasConversion(AnomaliaAConverter)
            .HasMaxLength(CodigosAnomaliaEvento.LongitudMaxima)
            .IsRequired(false);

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

        // Fase 7: eventos de un participante dentro de la reunión (reconstrucción de intervalos y vinculación manual).
        builder.HasIndex(e => new { e.ReunionVirtualId, e.IdParticipanteExterno })
            .HasDatabaseName("IX_EventosParticipante_ReunionVirtualId_IdParticipanteExterno");
    }
}
