using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>Implementación EF Core de <see cref="IUsuarioRepository"/> (entidades rastreadas, para modificarlas).</summary>
internal sealed class UsuarioRepository(AulaCheckDbContext db) : IUsuarioRepository
{
    /// <inheritdoc />
    public Task<Usuario?> ObtenerPorEmailAsync(string emailNormalizado, CancellationToken cancellationToken = default)
        => db.Usuarios.SingleOrDefaultAsync(u => u.Email == emailNormalizado, cancellationToken);

    /// <inheritdoc />
    public Task<Usuario?> ObtenerPorIdAsync(int id, CancellationToken cancellationToken = default)
        => db.Usuarios.SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task GuardarCambiosAsync(CancellationToken cancellationToken = default)
        => db.SaveChangesAsync(cancellationToken);
}
