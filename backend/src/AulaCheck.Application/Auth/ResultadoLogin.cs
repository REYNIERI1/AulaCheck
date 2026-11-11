using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Abstractions.Security;

namespace AulaCheck.Application.Auth;

/// <summary>Desenlace de un intento de inicio de sesión.</summary>
public enum EstadoLogin
{
    /// <summary>Credenciales válidas, usuario activo y no bloqueado: se emitió un token.</summary>
    Exitoso = 1,

    /// <summary>Correo inexistente, contraseña incorrecta o usuario inactivo (respuesta 401 genérica).</summary>
    CredencialesInvalidas = 2,

    /// <summary>Cuenta bloqueada temporalmente por intentos fallidos (respuesta 429).</summary>
    Bloqueado = 3,
}

/// <summary>Resultado tipado de <see cref="AuthService.LoginAsync"/>.</summary>
/// <param name="Estado">Desenlace del intento.</param>
/// <param name="Sesion">Token y datos del usuario; solo si <see cref="EstadoLogin.Exitoso"/>.</param>
/// <param name="ReintentarEnSegundos">Segundos restantes de bloqueo; solo si <see cref="EstadoLogin.Bloqueado"/>.</param>
public sealed record ResultadoLogin(EstadoLogin Estado, SesionIniciada? Sesion, int? ReintentarEnSegundos)
{
    /// <summary>Inicio de sesión correcto.</summary>
    public static ResultadoLogin Exitoso(SesionIniciada sesion) => new(EstadoLogin.Exitoso, sesion, null);

    /// <summary>Credenciales inválidas (mensaje genérico).</summary>
    public static ResultadoLogin CredencialesInvalidas() => new(EstadoLogin.CredencialesInvalidas, null, null);

    /// <summary>Cuenta bloqueada; <paramref name="segundos"/> hasta que se libere.</summary>
    public static ResultadoLogin Bloqueado(int segundos) => new(EstadoLogin.Bloqueado, null, segundos);
}

/// <summary>Sesión iniciada: token emitido y datos públicos del usuario.</summary>
public sealed record SesionIniciada(TokenEmitido Token, UsuarioAutenticado Usuario);

/// <summary>Datos públicos del usuario autenticado.</summary>
public sealed record UsuarioAutenticado(int Id, string Email, string NombreCompleto, string Rol);

/// <summary>Perfil del usuario actual (<c>GET /api/auth/me</c>). Las fechas están en UTC.</summary>
public sealed record PerfilUsuarioActual(
    int Id,
    string Email,
    string NombreCompleto,
    string Rol,
    bool Activo,
    DateTime? UltimoAccesoUtc,
    PerfilDocente? Docente,
    PerfilEstudiante? Estudiante);
