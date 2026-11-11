using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Integracion;

/// <summary>
/// Tabla <c>integracion.VinculosExternos</c>. Es polimórfica (TipoEntidad + EntidadId), por eso no tiene FK física.
/// </summary>
internal sealed class VinculoExternoConfiguration : IEntityTypeConfiguration<VinculoExterno>
{
    public void Configure(EntityTypeBuilder<VinculoExterno> builder)
    {
        builder.ToTable("VinculosExternos", Esquemas.Integracion, t =>
            t.HasCheckConstraint(
                "CK_VinculosExternos_TipoEntidad",
                ConfiguracionComun.CheckEnum<TipoEntidadExterna>("TipoEntidad")));

        builder.HasKey(v => v.Id).HasName("PK_VinculosExternos");
        builder.Property(v => v.Id).UseIdentityColumn();

        builder.Property(v => v.Proveedor).HasMaxLength(30).IsRequired();
        builder.Property(v => v.TipoEntidad)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(v => v.EntidadId);
        builder.Property(v => v.IdExterno).HasMaxLength(100).IsRequired();

        builder.HasIndex(v => new { v.Proveedor, v.TipoEntidad, v.IdExterno })
            .IsUnique()
            .HasDatabaseName("UX_VinculosExternos_Proveedor_TipoEntidad_IdExterno");
        builder.HasIndex(v => new { v.Proveedor, v.TipoEntidad, v.EntidadId })
            .IsUnique()
            .HasDatabaseName("UX_VinculosExternos_Proveedor_TipoEntidad_EntidadId");
    }
}
