using AulaCheck.Domain.Entities.Academico;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.Asignaturas</c>.</summary>
internal sealed class AsignaturaConfiguration : IEntityTypeConfiguration<Asignatura>
{
    public void Configure(EntityTypeBuilder<Asignatura> builder)
    {
        builder.ToTable("Asignaturas", Esquemas.Academico);

        builder.HasKey(a => a.Id).HasName("PK_Asignaturas");
        builder.Property(a => a.Id).UseIdentityColumn();

        builder.Property(a => a.Codigo).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Nombre).HasMaxLength(150).IsRequired();
        builder.Property(a => a.Seccion).HasMaxLength(10).IsRequired();
        builder.Property(a => a.Periodo).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Activa).HasDefaultValue(true).ValueGeneratedNever();

        builder.HasOne(a => a.Docente)
            .WithMany(d => d.Asignaturas)
            .HasForeignKey(a => a.DocenteId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Asignaturas_Docentes_DocenteId");

        builder.HasIndex(a => new { a.Codigo, a.Seccion, a.Periodo })
            .IsUnique()
            .HasDatabaseName("UX_Asignaturas_Codigo_Seccion_Periodo");
        builder.HasIndex(a => a.DocenteId).HasDatabaseName("IX_Asignaturas_DocenteId");
    }
}
