using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Seguridad;

/// <summary>Tabla <c>seguridad.Usuarios</c>.</summary>
internal sealed class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.ToTable("Usuarios", Esquemas.Seguridad, t =>
            t.HasCheckConstraint("CK_Usuarios_Rol", ConfiguracionComun.CheckEnum<RolUsuario>("Rol")));

        builder.HasKey(u => u.Id).HasName("PK_Usuarios");
        builder.Property(u => u.Id).UseIdentityColumn();

        builder.Property(u => u.Email).HasMaxLength(256).IsRequired();
        builder.Property(u => u.PasswordHash).HasMaxLength(512).IsRequired();
        builder.Property(u => u.NombreCompleto).HasMaxLength(150).IsRequired();
        builder.Property(u => u.Rol)
            .HasConversion<string>()
            .HasMaxLength(ConfiguracionComun.LongitudEnum)
            .IsRequired();

        // El dominio siempre asigna el valor; el DEFAULT queda para inserciones manuales (SSMS).
        // ValueGeneratedNever evita que EF omita "false" al insertar (bool con default distinto de false).
        builder.Property(u => u.Activo).HasDefaultValue(true).ValueGeneratedNever();
        builder.Property(u => u.CreadoEnUtc).HasDefaultValueSql(ConfiguracionComun.AhoraUtcSql);
        builder.Property(u => u.UltimoAccesoUtc);

        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName("UX_Usuarios_Email");

        // Las relaciones 1:1 con Docente y Estudiante se configuran desde esas entidades (lado dependiente).
    }
}
