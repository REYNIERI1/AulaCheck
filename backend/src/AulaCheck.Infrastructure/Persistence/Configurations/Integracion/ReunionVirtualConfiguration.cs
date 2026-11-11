using AulaCheck.Domain.Entities.Integracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Integracion;

/// <summary>Tabla <c>integracion.ReunionesVirtuales</c> (hoy, reuniones de ZoomSimulator).</summary>
internal sealed class ReunionVirtualConfiguration : IEntityTypeConfiguration<ReunionVirtual>
{
    public void Configure(EntityTypeBuilder<ReunionVirtual> builder)
    {
        builder.ToTable("ReunionesVirtuales", Esquemas.Integracion);

        builder.HasKey(r => r.Id).HasName("PK_ReunionesVirtuales");
        builder.Property(r => r.Id).UseIdentityColumn();

        builder.Property(r => r.Proveedor).HasMaxLength(30).IsRequired();
        builder.Property(r => r.IdReunionExterna).HasMaxLength(100).IsRequired();
        builder.Property(r => r.CreadaEnUtc).IsRequired();

        // 1:1 unidireccional: SesionClase (esquema academico) no conoce la reunión.
        builder.HasOne(r => r.SesionClase)
            .WithOne()
            .HasForeignKey<ReunionVirtual>(r => r.SesionClaseId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_ReunionesVirtuales_SesionesClase_SesionClaseId");

        builder.HasIndex(r => r.SesionClaseId).IsUnique().HasDatabaseName("UX_ReunionesVirtuales_SesionClaseId");
        builder.HasIndex(r => new { r.Proveedor, r.IdReunionExterna })
            .IsUnique()
            .HasDatabaseName("UX_ReunionesVirtuales_Proveedor_IdReunionExterna");
    }
}
