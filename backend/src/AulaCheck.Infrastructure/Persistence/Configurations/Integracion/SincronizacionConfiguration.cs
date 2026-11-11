using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Integracion;

/// <summary>Tabla <c>integracion.Sincronizaciones</c> (bitácora).</summary>
internal sealed class SincronizacionConfiguration : IEntityTypeConfiguration<Sincronizacion>
{
    public void Configure(EntityTypeBuilder<Sincronizacion> builder)
    {
        builder.ToTable("Sincronizaciones", Esquemas.Integracion, t =>
            t.HasCheckConstraint(
                "CK_Sincronizaciones_Resultado",
                ConfiguracionComun.CheckEnum<ResultadoSincronizacion>("Resultado")));

        builder.HasKey(s => s.Id).HasName("PK_Sincronizaciones");
        builder.Property(s => s.Id).UseIdentityColumn();

        builder.Property(s => s.Proveedor).HasMaxLength(30).IsRequired();
        builder.Property(s => s.Tipo).HasMaxLength(30).IsRequired();
        builder.Property(s => s.InicioUtc).IsRequired();
        builder.Property(s => s.FinUtc);
        builder.Property(s => s.Resultado)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();
        builder.Property(s => s.Detalle); // nvarchar(max)
    }
}
