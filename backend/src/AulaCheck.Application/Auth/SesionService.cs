using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Entities.Seguridad;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Auth;

/// <summary>Desenlace de la validación de sesión de un token ya verificado (firma, emisor, audiencia y vigencia).</summary>
public enum ResultadoValidacionSesion
{
    /// <summary>La sesión es válida.</summary>
    Valida = 1,

    /// <summary>El usuario (<c>sub</c>) no existe.</summary>
    UsuarioInexistente = 2,

    /// <summary>El usuario está inactivo.</summary>
    UsuarioInactivo = 3,

    /// <summary>El token no trae el claim <c>sst</c> o no es un GUID válido (p. ej. tokens anteriores a la Fase 4).</summary>
    SinSello = 4,

    /// <summary>El <c>sst</c> no coincide con el sello actual (se cerraron todas las sesiones).</summary>
    SelloNoCoincide = 5,

    /// <summary>El token no trae un <c>jti</c> válido.</summary>
    SinJti = 6,

    /// <summary>El <c>jti</c> está en la lista de revocados (se cerró esta sesión).</summary>
    TokenRevocado = 7,
}

/// <summary>
/// Validación de sesión en cada petición autenticada, cierre de la sesión actual (revocación del <c>jti</c>) y cierre
/// de todas las sesiones (rotación del sello de seguridad). Nunca recibe ni registra el token completo.
/// </summary>
public sealed partial class SesionService
{
    private readonly ISesionesRepository _sesiones;
    private readonly TimeProvider _timeProvider;
    private readonly IOptions<JwtOptions> _jwtOptions;
    private readonly ILogger<SesionService> _logger;

    /// <summary>Crea el servicio.</summary>
    public SesionService(
        ISesionesRepository sesiones,
        TimeProvider timeProvider,
        IOptions<JwtOptions> jwtOptions,
        ILogger<SesionService> logger)
    {
        ArgumentNullException.ThrowIfNull(sesiones);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(jwtOptions);
        ArgumentNullException.ThrowIfNull(logger);

        _sesiones = sesiones;
        _timeProvider = timeProvider;
        _jwtOptions = jwtOptions;
        _logger = logger;
    }

    /// <summary>
    /// Valida la sesión de un token cuya firma y vigencia ya se verificaron. Primero se descartan, sin ir a la base,
    /// los tokens sin <c>sst</c> o <c>jti</c>; después se consulta el estado del usuario (búsqueda por clave primaria)
    /// y, solo si es correcto, la lista de revocados (búsqueda por índice único).
    /// </summary>
    /// <param name="usuarioId">Claim <c>sub</c>.</param>
    /// <param name="sello">Claim <c>sst</c> (texto).</param>
    /// <param name="jti">Claim <c>jti</c>.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    public async Task<ResultadoValidacionSesion> ValidarAsync(
        int usuarioId,
        string? sello,
        string? jti,
        CancellationToken cancellationToken = default)
    {
        if (usuarioId <= 0)
        {
            return ResultadoValidacionSesion.UsuarioInexistente;
        }

        if (string.IsNullOrWhiteSpace(sello) || !Guid.TryParse(sello, out var selloToken) || selloToken == Guid.Empty)
        {
            return ResultadoValidacionSesion.SinSello;
        }

        // Mismo criterio que al revocar (TokenRevocado recorta el jti con Guard.Texto): observación O-3.
        jti = jti?.Trim();
        if (string.IsNullOrEmpty(jti) || jti.Length > TokenRevocado.JtiMaxLength)
        {
            return ResultadoValidacionSesion.SinJti;
        }

        var estado = await _sesiones.ObtenerEstadoSesionAsync(usuarioId, cancellationToken);
        if (estado is null)
        {
            return ResultadoValidacionSesion.UsuarioInexistente;
        }

        if (!estado.Activo)
        {
            return ResultadoValidacionSesion.UsuarioInactivo;
        }

        if (estado.SelloSeguridad != selloToken)
        {
            return ResultadoValidacionSesion.SelloNoCoincide;
        }

        return await _sesiones.EstaRevocadoAsync(jti, cancellationToken)
            ? ResultadoValidacionSesion.TokenRevocado
            : ResultadoValidacionSesion.Valida;
    }

    /// <summary>
    /// Cierra la sesión actual: guarda el <c>jti</c> del token hasta su <c>exp</c> y elimina los registros vencidos
    /// del mismo usuario. Es idempotente.
    /// </summary>
    /// <param name="usuarioId">Claim <c>sub</c>.</param>
    /// <param name="jti">Claim <c>jti</c>.</param>
    /// <param name="expiraUtc">Claim <c>exp</c>, en UTC.</param>
    /// <param name="cancellationToken">Cancelación.</param>
    /// <exception cref="ArgumentException">Si el <c>jti</c> o el usuario no son válidos.</exception>
    public async Task CerrarSesionAsync(int usuarioId, string jti, DateTime expiraUtc, CancellationToken cancellationToken = default)
    {
        var ahora = _timeProvider.GetUtcNow().UtcDateTime;
        var token = new TokenRevocado(jti, usuarioId, DateTime.SpecifyKind(expiraUtc, DateTimeKind.Utc), ahora);

        // Un token sigue aceptándose durante la tolerancia de reloj después de su 'exp': los registros se conservan
        // ese margen adicional antes de eliminarlos, para que un token revocado no vuelva a servir en esa ventana.
        var tolerancia = TimeSpan.FromSeconds(Math.Max(0, _jwtOptions.Value.ClockSkewSeconds));
        await _sesiones.RevocarAsync(token, ahora - tolerancia, cancellationToken);

        LogSesionCerrada(_logger, usuarioId);
    }

    /// <summary>
    /// Cierra todas las sesiones del usuario rotando su sello de seguridad: todos sus tokens, incluido el actual,
    /// dejan de servir. Devuelve <c>false</c> si el usuario no existe.
    /// </summary>
    public async Task<bool> CerrarTodasAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        if (usuarioId <= 0)
        {
            return false;
        }

        var rotado = await _sesiones.RotarSelloSeguridadAsync(usuarioId, cancellationToken);
        if (rotado)
        {
            LogTodasLasSesionesCerradas(_logger, usuarioId);
        }

        return rotado;
    }

    [LoggerMessage(EventId = 1101, Level = LogLevel.Information, Message = "Sesión cerrada (token revocado). UsuarioId={UsuarioId}")]
    private static partial void LogSesionCerrada(ILogger logger, int usuarioId);

    [LoggerMessage(EventId = 1102, Level = LogLevel.Information, Message = "Todas las sesiones cerradas (sello rotado). UsuarioId={UsuarioId}")]
    private static partial void LogTodasLasSesionesCerradas(ILogger logger, int usuarioId);
}
