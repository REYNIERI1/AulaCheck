using AulaCheck.Domain.Entities.Academico;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.Estudiantes</c>.</summary>
internal sealed class EstudianteConfiguration : IEntityTypeConfiguration<Estudiante>
{
    public void Configure(EntityTypeBuilder<Estudiante> builder)
    {
        builder.ToTable("Estudiantes", Esquemas.Academico);

        builder.HasKey(e => e.Id).HasName("PK_Estudiantes");
        builder.Property(e => e.Id).UseIdentityColumn();

        builder.Property(e => e.NumeroCuenta).HasMaxLength(20).IsRequired();
        builder.Property(e => e.NombreCompleto).HasMaxLength(150).IsRequired();
        builder.Property(e => e.EmailInstitucional).HasMaxLength(256).IsRequired();
        builder.Property(e => e.Activo).HasDefaultValue(true).ValueGeneratedNever();

        // Usuario opcional (un estudiante puede existir sin cuenta).
        // N:1 sin navegación inversa (D-01): la unicidad la garantiza el índice filtrado UX_Estudiantes_UsuarioId.
        // Con 1:1, EF desvinculaba en silencio al primer estudiante; ahora la base rechaza el segundo (2601).
        builder.HasOne(e => e.Usuario)
            .WithMany()
            .HasForeignKey(e => e.UsuarioId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Estudiantes_Usuarios_UsuarioId");

        builder.HasIndex(e => e.UsuarioId)
            .IsUnique()
            .HasFilter("[UsuarioId] IS NOT NULL")
            .HasDatabaseName("UX_Estudiantes_UsuarioId");
        builder.HasIndex(e => e.NumeroCuenta).IsUnique().HasDatabaseName("UX_Estudiantes_NumeroCuenta");
        builder.HasIndex(e => e.EmailInstitucional).IsUnique().HasDatabaseName("UX_Estudiantes_EmailInstitucional");
    }
}
