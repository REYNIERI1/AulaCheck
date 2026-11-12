using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using AulaCheck.Application.Auth;

namespace AulaCheck.Api.Contracts;

/// <summary>Petición de <c>POST /api/auth/login</c>. Si no es válida, la API responde 400 (ValidationProblemDetails).</summary>
public sealed record LoginRequest
{
    /// <summary>Correo de acceso (máx. 256 caracteres).</summary>
    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
    [MaxLength(256, ErrorMessage = "El correo no puede superar 256 caracteres.")]
    public string? Email { get; init; }

    /// <summary>Contraseña (máx. 128 caracteres). Nunca se registra.</summary>
    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [MaxLength(128, ErrorMessage = "La contraseña no puede superar 128 caracteres.")]
    public string? Password { get; init; }

    /// <summary>
    /// Representación segura para logs (p. ej. el evento 102 de MVC en nivel Trace): el correo va enmascarado y la
    /// contraseña nunca se incluye. Reemplaza al <c>PrintMembers</c> generado del record.
    /// </summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Email = ").Append(AuthService.EnmascararEmail(Email)).Append(", Password = ***");
        return true;
    }
}

/// <summary>Respuesta 200 de <c>POST /api/auth/login</c>.</summary>
/// <param name="AccessToken">JWT de acceso.</param>
/// <param name="TokenType">Siempre <c>Bearer</c>.</param>
/// <param name="ExpiresAtUtc">Expiración del token (UTC).</param>
/// <param name="ExpiresInSeconds">Segundos de validez.</param>
/// <param name="User">Datos públicos del usuario.</param>
public sealed record LoginResponse(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc,
    int ExpiresInSeconds,
    LoginUserResponse User)
{
    /// <summary>Representación segura para logs: nunca incluye el token de acceso.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("AccessToken = ***, TokenType = ").Append(TokenType)
            .Append(", ExpiresAtUtc = ").Append(ExpiresAtUtc.ToString("O", CultureInfo.InvariantCulture))
            .Append(", ExpiresInSeconds = ").Append(ExpiresInSeconds.ToString(CultureInfo.InvariantCulture))
            .Append(", User = ").Append(User);
        return true;
    }
}

/// <summary>Usuario autenticado dentro de <see cref="LoginResponse"/>.</summary>
public sealed record LoginUserResponse(int Id, string Email, string NombreCompleto, string Rol)
{
    /// <summary>Representación segura para logs: correo y nombre enmascarados (criterio D-B1).</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", Email = ").Append(DatosEnmascarados.Email(Email))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", Rol = ").Append(Rol);
        return true;
    }
}

/// <summary>Respuesta 200 de <c>GET /api/auth/me</c>. <c>docente</c> y <c>estudiante</c> son <c>null</c> si no aplican.</summary>
public sealed record MeResponse(
    int Id,
    string Email,
    string NombreCompleto,
    string Rol,
    bool Activo,
    DateTime? UltimoAccesoUtc,
    MeDocenteResponse? Docente,
    MeEstudianteResponse? Estudiante)
{
    /// <summary>Representación segura para logs: correo y nombre enmascarados (criterio D-B1).</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", Email = ").Append(DatosEnmascarados.Email(Email))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", Rol = ").Append(Rol)
            .Append(", Activo = ").Append(Activo ? "True" : "False")
            .Append(", UltimoAccesoUtc = ").Append(DatosEnmascarados.Fecha(UltimoAccesoUtc))
            .Append(", Docente = ").Append(Docente?.ToString() ?? "null")
            .Append(", Estudiante = ").Append(Estudiante?.ToString() ?? "null");
        return true;
    }
}

/// <summary>Perfil de docente en <see cref="MeResponse"/>.</summary>
public sealed record MeDocenteResponse(int Id, string CodigoEmpleado, string? Departamento);

/// <summary>Ficha de estudiante en <see cref="MeResponse"/>.</summary>
public sealed record MeEstudianteResponse(int Id, string NumeroCuenta, string EmailInstitucional)
{
    /// <summary>Representación segura para logs: número de cuenta y correo enmascarados (D-B1).</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", EmailInstitucional = ").Append(DatosEnmascarados.Email(EmailInstitucional));
        return true;
    }
}
