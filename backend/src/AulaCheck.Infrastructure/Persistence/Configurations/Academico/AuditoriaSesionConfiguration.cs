using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>
/// Tabla <c>academico.AuditoriaSesiones</c> (Fase 6): entradas inmutables de auditoría de las sesiones de clase.
/// </summary>
internal sealed class AuditoriaSesionConfiguration : IEntityTypeConfiguration<AuditoriaSesion>
{
    /// <summary>Longitud de <c>Accion</c> (Fase 7: ampliada de 20 a 30).</summary>
    public const int LongitudAccion = 30;

    public void Configure(EntityTypeBuilder<AuditoriaSesion> builder)
    {
        builder.ToTable("AuditoriaSesiones", Esquemas.Academico, t =>
            t.HasCheckConstraint("CK_AuditoriaSesiones_Accion", ConfiguracionComun.CheckEnum<AccionAuditoriaSesion>("Accion")));

        builder.HasKey(a => a.Id).HasName("PK_AuditoriaSesiones");
        builder.Property(a => a.Id).UseIdentityColumn(); // bigint

        // nvarchar(30) desde la Fase 7: ParticipanteVinculado tiene 21 caracteres (se amplió desde nvarchar(20)).
        builder.Property(a => a.Accion)
            .HasConversion<string>()
            .HasMaxLength(LongitudAccion)
            .IsRequired();

        // La fija el servidor (TimeProvider); sin DEFAULT para que nunca se registre una hora distinta de la del dominio.
        builder.Property(a => a.FechaUtc).IsRequired();

        // JSON sin datos personales. nvarchar(4000), coherente con AuditoriaSesion.DetalleLongitudMaxima.
        builder.Property(a => a.Detalle).HasMaxLength(AuditoriaSesion.DetalleLongitudMaxima);

        // NO ACTION: las sesiones no se borran (se cancelan), así que la auditoría nunca queda huérfana.
        // Sin colección inversa en SesionClase.
        builder.HasOne(a => a.SesionClase)
            .WithMany()
            .HasForeignKey(a => a.SesionClaseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_AuditoriaSesiones_SesionesClase_SesionClaseId");

        // NO ACTION: los usuarios se desactivan, no se borran.
        builder.HasOne(a => a.Usuario)
            .WithMany()
            .HasForeignKey(a => a.UsuarioId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_AuditoriaSesiones_Usuarios_UsuarioId");

        // Auditoría de una sesión, de la más antigua a la más reciente. También sirve a la FK de SesionClaseId.
        builder.HasIndex(a => new { a.SesionClaseId, a.FechaUtc })
            .HasDatabaseName("IX_AuditoriaSesiones_SesionClaseId_FechaUtc");

        // Listado global del administrador (orden por fecha y filtros ?desde= / ?hasta=).
        builder.HasIndex(a => a.FechaUtc).HasDatabaseName("IX_AuditoriaSesiones_FechaUtc");

        // Sirve a la FK de UsuarioId (comprobación al borrar o desactivar usuarios) y al filtro ?usuarioId=.
        builder.HasIndex(a => new { a.UsuarioId, a.FechaUtc })
            .HasDatabaseName("IX_AuditoriaSesiones_UsuarioId_FechaUtc");
    }
}
