namespace AulaCheck.Application.Auth;

/// <summary>Configuración de la protección del inicio de sesión (sección <c>Auth</c>).</summary>
public sealed class AuthOptions
{
    /// <summary>Nombre de la sección de configuración.</summary>
    public const string SectionName = "Auth";

    /// <summary>Bloqueo por cuenta tras contraseñas incorrectas consecutivas.</summary>
    public LockoutOptions Lockout { get; set; } = new();

    /// <summary>Límite de intentos por cliente (IP) en <c>/api/auth/login</c>.</summary>
    public RateLimitOptions RateLimit { get; set; } = new();
}

/// <summary>Bloqueo por cuenta (sección <c>Auth:Lockout</c>).</summary>
public sealed class LockoutOptions
{
    /// <summary>Contraseñas incorrectas consecutivas que provocan el bloqueo.</summary>
    public int MaxFailedAttempts { get; set; } = 5;

    /// <summary>Duración del bloqueo, en minutos.</summary>
    public int LockoutMinutes { get; set; } = 15;
}

/// <summary>Límite de intentos por cliente (sección <c>Auth:RateLimit</c>), con ventana fija.</summary>
public sealed class RateLimitOptions
{
    /// <summary>Peticiones permitidas por ventana.</summary>
    public int PermitLimit { get; set; } = 10;

    /// <summary>Duración de la ventana, en segundos.</summary>
    public int WindowSeconds { get; set; } = 60;
}
