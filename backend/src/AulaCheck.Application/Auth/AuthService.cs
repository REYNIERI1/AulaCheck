using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AulaCheck.Application.Auth;

/// <summary>
/// Caso de uso de inicio de sesión y del perfil del usuario actual. No lanza excepciones en el flujo normal:
/// devuelve <see cref="ResultadoLogin"/>. Nunca registra contraseñas, hashes ni tokens.
/// </summary>
public sealed partial class AuthService
{
    // Hash ficticio contra el que se verifica cuando el correo no existe, para igualar el costo de la respuesta.
    private static string? _hashFicticio;

    private readonly IUsuarioRepository _usuarios;
    private readonly IPerfilesAcademicos _perfiles;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _tokens;
    private readonly AuthOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuthService> _logger;

    /// <summary>Crea el servicio.</summary>
    public AuthService(
        IUsuarioRepository usuarios,
        IPerfilesAcademicos perfiles,
        IPasswordHasher passwordHasher,
        IJwtTokenService tokens,
        IOptions<AuthOptions> options,
        TimeProvider timeProvider,
        ILogger<AuthService> logger)
    {
        ArgumentNullException.ThrowIfNull(usuarios);
        ArgumentNullException.ThrowIfNull(perfiles);
        ArgumentNullException.ThrowIfNull(passwordHasher);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _usuarios = usuarios;
        _perfiles = perfiles;
        _passwordHasher = passwordHasher;
        _tokens = tokens;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Normaliza un correo: sin espacios extremos y en minúsculas (cultura invariante).</summary>
    public static string NormalizarEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>
    /// Enmascara un correo para los logs: las 2 primeras letras de la parte local, <c>***</c> y el dominio
    /// (p. ej. <c>do***@demo.aulacheck.test</c>).
    /// </summary>
    public static string EnmascararEmail(string? email)
    {
        var normalizado = NormalizarEmail(email);
        var at = normalizado.LastIndexOf('@');
        if (at < 0)
        {
            return "***";
        }

        var local = normalizado[..at];
        var visible = local.Length <= 2 ? local : local[..2];
        return visible + "***" + normalizado[at..];
    }

    /// <summary>Intenta iniciar sesión con correo y contraseña.</summary>
    public async Task<ResultadoLogin> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var emailNormalizado = NormalizarEmail(email);
        password ??= string.Empty;

        var usuario = await _usuarios.ObtenerPorEmailAsync(emailNormalizado, cancellationToken);
        if (usuario is null)
        {
            // Mismo costo que un correo existente: se verifica contra un hash ficticio.
            _ = _passwordHasher.Verify(ObtenerHashFicticio(), password);
            LogLoginFallido(_logger, EnmascararEmail(emailNormalizado));
            return ResultadoLogin.CredencialesInvalidas();
        }

        if (!usuario.Activo)
        {
            // Mismo costo y mismo mensaje que una contraseña incorrecta.
            _ = _passwordHasher.Verify(usuario.PasswordHash, password);
            LogLoginFallido(_logger, EnmascararEmail(emailNormalizado));
            return ResultadoLogin.CredencialesInvalidas();
        }

        var ahora = _timeProvider.GetUtcNow().UtcDateTime;
        if (usuario.EstaBloqueado(ahora))
        {
            LogLoginCuentaBloqueada(_logger, usuario.Id);
            return ResultadoLogin.Bloqueado(SegundosRestantes(usuario.BloqueadoHastaUtc!.Value, ahora));
        }

        if (!_passwordHasher.Verify(usuario.PasswordHash, password))
        {
            var bloqueada = usuario.RegistrarIntentoFallido(
                ahora,
                _options.Lockout.MaxFailedAttempts,
                TimeSpan.FromMinutes(_options.Lockout.LockoutMinutes));
            await _usuarios.GuardarCambiosAsync(cancellationToken);

            LogLoginFallido(_logger, EnmascararEmail(emailNormalizado));
            if (bloqueada)
            {
                LogCuentaBloqueada(_logger, usuario.Id, _options.Lockout.LockoutMinutes);
            }

            return ResultadoLogin.CredencialesInvalidas();
        }

        usuario.RegistrarAccesoExitoso(ahora);
        await _usuarios.GuardarCambiosAsync(cancellationToken);

        var token = await EmitirTokenAsync(usuario, cancellationToken);
        LogLoginExitoso(_logger, usuario.Id);

        return ResultadoLogin.Exitoso(new SesionIniciada(
            token,
            new UsuarioAutenticado(usuario.Id, usuario.Email, usuario.NombreCompleto, usuario.Rol.ToString())));
    }

    /// <summary>
    /// Devuelve el perfil del usuario autenticado, o <c>null</c> si ya no existe o está inactivo (respuesta 401).
    /// </summary>
    public async Task<PerfilUsuarioActual?> ObtenerUsuarioActualAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        if (usuarioId <= 0)
        {
            return null;
        }

        var usuario = await _usuarios.ObtenerPorIdAsync(usuarioId, cancellationToken);
        if (usuario is null || !usuario.Activo)
        {
            return null;
        }

        var docente = usuario.Rol == RolUsuario.Docente
            ? await _perfiles.ObtenerDocentePorUsuarioIdAsync(usuario.Id, cancellationToken)
            : null;
        var estudiante = usuario.Rol == RolUsuario.Estudiante
            ? await _perfiles.ObtenerEstudiantePorUsuarioIdAsync(usuario.Id, cancellationToken)
            : null;

        return new PerfilUsuarioActual(
            usuario.Id,
            usuario.Email,
            usuario.NombreCompleto,
            usuario.Rol.ToString(),
            usuario.Activo,
            ComoUtc(usuario.UltimoAccesoUtc),
            docente,
            estudiante);
    }

    private async Task<TokenEmitido> EmitirTokenAsync(Usuario usuario, CancellationToken cancellationToken)
    {
        int? docenteId = null;
        int? estudianteId = null;
        if (usuario.Rol == RolUsuario.Docente)
        {
            docenteId = (await _perfiles.ObtenerDocentePorUsuarioIdAsync(usuario.Id, cancellationToken))?.Id;
        }
        else if (usuario.Rol == RolUsuario.Estudiante)
        {
            estudianteId = (await _perfiles.ObtenerEstudiantePorUsuarioIdAsync(usuario.Id, cancellationToken))?.Id;
        }

        return _tokens.CrearToken(new DatosToken(
            usuario.Id, usuario.Email, usuario.NombreCompleto, usuario.Rol, docenteId, estudianteId)
        {
            SelloSeguridad = usuario.SelloSeguridad,
        });
    }

    private string ObtenerHashFicticio()
        => LazyInitializer.EnsureInitialized(ref _hashFicticio, () => _passwordHasher.Hash(Guid.NewGuid().ToString("N")));

    private static int SegundosRestantes(DateTime hastaUtc, DateTime ahoraUtc)
        => Math.Max(1, (int)Math.Ceiling((hastaUtc - ahoraUtc).TotalSeconds));

    // Las fechas leídas de SQL Server llegan con Kind=Unspecified; se marcan como UTC para serializarlas con 'Z'.
    private static DateTime? ComoUtc(DateTime? fecha)
        => fecha is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : null;

    [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Inicio de sesión exitoso. UsuarioId={UsuarioId}")]
    private static partial void LogLoginExitoso(ILogger logger, int usuarioId);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Warning, Message = "Inicio de sesión fallido para {EmailEnmascarado}")]
    private static partial void LogLoginFallido(ILogger logger, string emailEnmascarado);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Warning, Message = "Cuenta bloqueada temporalmente por intentos fallidos. UsuarioId={UsuarioId}, Minutos={Minutos}")]
    private static partial void LogCuentaBloqueada(ILogger logger, int usuarioId, int minutos);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Warning, Message = "Intento de inicio de sesión en una cuenta bloqueada. UsuarioId={UsuarioId}")]
    private static partial void LogLoginCuentaBloqueada(ILogger logger, int usuarioId);
}
