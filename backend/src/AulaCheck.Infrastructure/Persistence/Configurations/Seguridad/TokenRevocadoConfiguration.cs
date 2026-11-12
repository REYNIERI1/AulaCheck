using AulaCheck.Domain.Entities.Seguridad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AulaCheck.Infrastructure.Persistence.Configurations.Seguridad;

/// <summary>
/// Tabla <c>seguridad.TokensRevocados</c> (Fase 4): lista de <c>jti</c> revocados por "cerrar sesión", que se
/// conservan solo hasta su expiración.
/// </summary>
internal sealed class TokenRevocadoConfiguration : IEntityTypeConfiguration<TokenRevocado>
{
    public void Configure(EntityTypeBuilder<TokenRevocado> builder)
    {
        builder.ToTable("TokensRevocados", Esquemas.Seguridad);

        builder.HasKey(t => t.Id).HasName("PK_TokensRevocados");
        builder.Property(t => t.Id).UseIdentityColumn(); // bigint

        builder.Property(t => t.Jti).HasMaxLength(TokenRevocado.JtiMaxLength).IsRequired();
        builder.Property(t => t.ExpiraEnUtc).IsRequired();

        // El dominio asigna el momento de la revocación; el DEFAULT queda para inserciones manuales.
        builder.Property(t => t.RevocadoEnUtc).HasDefaultValueSql(ConfiguracionComun.AhoraUtcSql);

        // Unidireccional y sin navegación: Usuario no conoce sus tokens revocados.
        // NO ACTION: un usuario con tokens revocados no se borra en cascada (los usuarios se desactivan, no se borran).
        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(t => t.UsuarioId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_TokensRevocados_Usuarios_UsuarioId");

        // Consulta de cada petición autenticada (EXISTS por jti) y garantía de idempotencia de la revocación.
        builder.HasIndex(t => t.Jti).IsUnique().HasDatabaseName("UX_TokensRevocados_Jti");

        // Sirve a la FK y a la limpieza de vencidos por usuario (UsuarioId = @u AND ExpiraEnUtc < @ahora).
        builder.HasIndex(t => new { t.UsuarioId, t.ExpiraEnUtc })
            .HasDatabaseName("IX_TokensRevocados_UsuarioId_ExpiraEnUtc");

        // Limpieza global de vencidos (mantenimiento).
        builder.HasIndex(t => t.ExpiraEnUtc).HasDatabaseName("IX_TokensRevocados_ExpiraEnUtc");
    }
}
