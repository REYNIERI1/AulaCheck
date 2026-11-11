using AulaCheck.Domain.Entities.Academico;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Academico;

/// <summary>Tabla <c>academico.Docentes</c>.</summary>
internal sealed class DocenteConfiguration : IEntityTypeConfiguration<Docente>
{
    public void Configure(EntityTypeBuilder<Docente> builder)
    {
        builder.ToTable("Docentes", Esquemas.Academico);

        builder.HasKey(d => d.Id).HasName("PK_Docentes");
        builder.Property(d => d.Id).UseIdentityColumn();

        builder.Property(d => d.CodigoEmpleado).HasMaxLength(20).IsRequired();
        builder.Property(d => d.Departamento).HasMaxLength(100);

        builder.HasOne(d => d.Usuario)
            .WithOne(u => u.Docente)
            .HasForeignKey<Docente>(d => d.UsuarioId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Docentes_Usuarios_UsuarioId");

        builder.HasIndex(d => d.UsuarioId).IsUnique().HasDatabaseName("UX_Docentes_UsuarioId");
        builder.HasIndex(d => d.CodigoEmpleado).IsUnique().HasDatabaseName("UX_Docentes_CodigoEmpleado");
    }
}
