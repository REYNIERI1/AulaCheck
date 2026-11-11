using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.SesionesClase</c>.</summary>
internal sealed class SesionClaseConfiguration : IEntityTypeConfiguration<SesionClase>
{
    public void Configure(EntityTypeBuilder<SesionClase> builder)
    {
        builder.ToTable("SesionesClase", Esquemas.Academico, t =>
        {
            t.HasCheckConstraint("CK_SesionesClase_Estado", ConfiguracionComun.CheckEnum<EstadoSesion>("Estado"));
            t.HasCheckConstraint("CK_SesionesClase_ToleranciaMinutos", "[ToleranciaMinutos] BETWEEN 0 AND 60");
            t.HasCheckConstraint("CK_SesionesClase_PorcentajeMinimo", "[PorcentajeMinimo] BETWEEN 0 AND 100");
            t.HasCheckConstraint("CK_SesionesClase_FinProgramado", "[FinProgramadoUtc] > [InicioProgramadoUtc]");
            t.HasCheckConstraint(
                "CK_SesionesClase_FinReal",
                "[FinRealUtc] IS NULL OR [InicioRealUtc] IS NULL OR [FinRealUtc] >= [InicioRealUtc]");
        });

        builder.HasKey(s => s.Id).HasName("PK_SesionesClase");
        builder.Property(s => s.Id).UseIdentityColumn();

        builder.Property(s => s.Titulo).HasMaxLength(150).IsRequired();
        builder.Property(s => s.InicioProgramadoUtc).IsRequired();
        builder.Property(s => s.FinProgramadoUtc).IsRequired();
        builder.Property(s => s.InicioRealUtc);
        builder.Property(s => s.FinRealUtc);
        builder.Property(s => s.Estado)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();

        // ValueGeneratedNever: EF siempre envía el valor del dominio (si no, un 0 se confundiría con "sin valor"
        // y SQL Server aplicaría el DEFAULT).
        builder.Property(s => s.ToleranciaMinutos)
            .HasDefaultValue(SesionClase.ToleranciaPorDefecto)
            .ValueGeneratedNever();
        builder.Property(s => s.PorcentajeMinimo)
            .HasPrecision(5, 2)
            .HasDefaultValue(SesionClase.PorcentajeMinimoPorDefecto)
            .ValueGeneratedNever();

        builder.HasOne(s => s.Asignatura)
            .WithMany(a => a.Sesiones)
            .HasForeignKey(s => s.AsignaturaId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_SesionesClase_Asignaturas_AsignaturaId");

        builder.HasIndex(s => new { s.AsignaturaId, s.InicioProgramadoUtc })
            .HasDatabaseName("IX_SesionesClase_AsignaturaId_InicioProgramadoUtc");
    }
}
