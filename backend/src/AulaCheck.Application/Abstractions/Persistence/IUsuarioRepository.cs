using AulaCheck.Domain.Entities.Seguridad;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Acceso de escritura a los usuarios (entidades rastreadas).</summary>
public interface IUsuarioRepository
{
    /// <summary>Obtiene un usuario por su correo ya normalizado (sin espacios extremos y en minúsculas).</summary>
    Task<Usuario?> ObtenerPorEmailAsync(string emailNormalizado, CancellationToken cancellationToken = default);

    /// <summary>Obtiene un usuario por su Id.</summary>
    Task<Usuario?> ObtenerPorIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Guarda los cambios pendientes de los usuarios obtenidos.</summary>
    Task GuardarCambiosAsync(CancellationToken cancellationToken = default);
}
