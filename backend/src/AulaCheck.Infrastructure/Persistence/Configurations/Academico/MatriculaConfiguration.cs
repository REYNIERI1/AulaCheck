using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.Matriculas</c>.</summary>
internal sealed class MatriculaConfiguration : IEntityTypeConfiguration<Matricula>
{
    public void Configure(EntityTypeBuilder<Matricula> builder)
    {
        builder.ToTable("Matriculas", Esquemas.Academico, t =>
            t.HasCheckConstraint("CK_Matriculas_Estado", ConfiguracionComun.CheckEnum<EstadoMatricula>("Estado")));

        builder.HasKey(m => m.Id).HasName("PK_Matriculas");
        builder.Property(m => m.Id).UseIdentityColumn();

        builder.Property(m => m.Estado)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();
        builder.Property(m => m.FechaMatriculaUtc).IsRequired();

        builder.HasOne(m => m.Asignatura)
            .WithMany(a => a.Matriculas)
            .HasForeignKey(m => m.AsignaturaId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Matriculas_Asignaturas_AsignaturaId");

        builder.HasOne(m => m.Estudiante)
            .WithMany(e => e.Matriculas)
            .HasForeignKey(m => m.EstudianteId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Matriculas_Estudiantes_EstudianteId");

        // El UNIQUE (AsignaturaId, EstudianteId) también sirve de índice para AsignaturaId.
        builder.HasIndex(m => new { m.AsignaturaId, m.EstudianteId })
            .IsUnique()
            .HasDatabaseName("UX_Matriculas_AsignaturaId_EstudianteId");
        builder.HasIndex(m => m.EstudianteId).HasDatabaseName("IX_Matriculas_EstudianteId");
    }
}
