using AulaCheck.Domain.Entities.Seguridad;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>
/// Persistencia del estado de las sesiones: sello de seguridad de los usuarios (<c>seguridad.Usuarios</c>) y lista
/// de tokens revocados (<c>seguridad.TokensRevocados</c>). Se consulta en CADA petición autenticada, así que las
/// lecturas deben ser proyecciones mínimas sobre índices.
/// </summary>
public interface ISesionesRepository
{
    /// <summary>
    /// Estado de sesión del usuario (solo Id, Activo y SelloSeguridad, sin rastreo), o <c>null</c> si no existe.
    /// </summary>
    Task<EstadoSesionUsuario?> ObtenerEstadoSesionAsync(int usuarioId, CancellationToken cancellationToken = default);

    /// <summary>Indica si el <paramref name="jti"/> está en la lista de tokens revocados.</summary>
    Task<bool> EstaRevocadoAsync(string jti, CancellationToken cancellationToken = default);

    /// <summary>
    /// Agrega el token a la lista de revocados y elimina los registros vencidos del
    /// MISMO usuario. Es idempotente: si el <c>jti</c> ya estaba revocado, no hace nada.
    /// <paramref name="vencidosAntesDeUtc"/> es el corte de la limpieza: se eliminan los registros con
    /// <c>ExpiraEnUtc</c> anterior (el servicio lo calcula como ahora menos la tolerancia de reloj).
    /// </summary>
    Task RevocarAsync(TokenRevocado token, DateTime vencidosAntesDeUtc, CancellationToken cancellationToken = default);

    /// <summary>Rota el sello de seguridad del usuario. Devuelve <c>false</c> si el usuario no existe.</summary>
    Task<bool> RotarSelloSeguridadAsync(int usuarioId, CancellationToken cancellationToken = default);
}

/// <summary>Datos mínimos para validar una sesión.</summary>
/// <param name="UsuarioId">Id del usuario.</param>
/// <param name="Activo">Si el usuario está activo.</param>
/// <param name="SelloSeguridad">Sello de seguridad actual.</param>
public sealed record EstadoSesionUsuario(int UsuarioId, bool Activo, Guid SelloSeguridad);
