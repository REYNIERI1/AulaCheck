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
        {
            t.HasCheckConstraint("CK_Usuarios_Rol", ConfiguracionComun.CheckEnum<RolUsuario>("Rol"));
            t.HasCheckConstraint("CK_Usuarios_IntentosFallidosConsecutivos", "[IntentosFallidosConsecutivos] >= 0");
        });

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

        // Bloqueo por intentos fallidos (Fase 3). El DEFAULT 0 rellena las filas existentes al agregar la columna.
        // ValueGeneratedNever: EF siempre envía el valor del dominio (incluido 0) y no lo trata como generado por la base.
        builder.Property(u => u.IntentosFallidosConsecutivos).HasDefaultValue(0).ValueGeneratedNever();
        builder.Property(u => u.BloqueadoHastaUtc);

        // Sello de seguridad (Fase 4, claim "sst"). El dominio asigna el Guid y lo rota en "cerrar todas las sesiones".
        // DEFAULT NEWID() solo rellena las filas existentes al agregar la columna (un valor distinto por fila) y
        // las inserciones manuales. ValueGeneratedNever: EF siempre envía el valor del dominio al insertar.
        builder.Property(u => u.SelloSeguridad)
            .HasColumnType("uniqueidentifier")
            .IsRequired()
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedNever();

        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName("UX_Usuarios_Email");

        // Docente y Estudiante referencian a Usuario como N:1 sin navegación inversa (se configuran en esas entidades);
        // la unicidad del vínculo la garantizan UX_Docentes_UsuarioId y UX_Estudiantes_UsuarioId.
    }
}
