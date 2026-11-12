using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using AulaCheck.Application.Auth;

namespace AulaCheck.Api.Contracts;

/// <summary>
/// Enmascarado de datos personales para el <c>ToString()</c> de los records (p. ej. el evento 102 de MVC en nivel
/// Trace). Mismo criterio que D-03: los logs nunca muestran el valor completo.
/// </summary>
internal static class DatosEnmascarados
{
    /// <summary>Correo: igual que <see cref="AuthService.EnmascararEmail"/> (<c>do***@dominio</c>).</summary>
    public static string Email(string? email) => AuthService.EnmascararEmail(email);

    /// <summary>Texto (nombre, número de cuenta): las 2 primeras letras + <c>***</c>; si es más corto, solo <c>***</c>.</summary>
    public static string Texto(string? texto)
    {
        var recortado = texto?.Trim() ?? string.Empty;
        return recortado.Length <= 2 ? "***" : recortado[..2] + "***";
    }

    /// <summary>Entero en formato invariable, o <c>null</c>.</summary>
    public static string Numero(int? valor) => valor?.ToString(CultureInfo.InvariantCulture) ?? "null";

    /// <summary>Fecha en formato ISO 8601 (<c>O</c>), o <c>null</c>.</summary>
    public static string Fecha(DateTime? valor) => valor?.ToString("O", CultureInfo.InvariantCulture) ?? "null";
}

/// <summary>Página de un listado: <c>{ items, total, pagina, tamano }</c>.</summary>
public sealed record PaginaResponse<T>(IReadOnlyList<T> Items, int Total, int Pagina, int Tamano);

/// <summary>Elemento de <c>GET /api/docentes</c>. Nunca incluye el hash de la contraseña ni el sello de seguridad.</summary>
public sealed record DocenteResponse(
    int Id,
    int UsuarioId,
    string CodigoEmpleado,
    string NombreCompleto,
    string Email,
    string? Departamento)
{
    /// <summary>Representación segura para logs: nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", UsuarioId = ").Append(DatosEnmascarados.Numero(UsuarioId))
            .Append(", CodigoEmpleado = ").Append(CodigoEmpleado)
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", Email = ").Append(DatosEnmascarados.Email(Email))
            .Append(", Departamento = ").Append(Departamento);
        return true;
    }
}

/// <summary>Docente dentro de <see cref="AsignaturaResponse"/>.</summary>
public sealed record DocenteResumenResponse(int Id, string NombreCompleto, string CodigoEmpleado)
{
    /// <summary>Representación segura para logs: nombre enmascarado.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", CodigoEmpleado = ").Append(CodigoEmpleado);
        return true;
    }
}

/// <summary>
/// <c>AsignaturaDto</c>. <c>EstudiantesMatriculados</c> cuenta solo las matrículas activas. La Fase 6 agrega los
/// parámetros de asistencia predeterminados (cambio aditivo; tienen valor por defecto en el constructor).
/// </summary>
public sealed record AsignaturaResponse(
    int Id,
    string Codigo,
    string Nombre,
    string Seccion,
    string Periodo,
    bool Activa,
    DocenteResumenResponse Docente,
    int EstudiantesMatriculados,
    int ToleranciaMinutosPredeterminada = 10,
    decimal PorcentajeMinimoPredeterminado = 75m);

/// <summary><c>EstudianteDto</c>. <c>UsuarioId</c> es <c>null</c> si no tiene cuenta.</summary>
public sealed record EstudianteResponse(
    int Id,
    string NumeroCuenta,
    string NombreCompleto,
    string EmailInstitucional,
    bool Activo,
    int? UsuarioId)
{
    /// <summary>Representación segura para logs: número de cuenta, nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(DatosEnmascarados.Numero(Id))
            .Append(", NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", EmailInstitucional = ").Append(DatosEnmascarados.Email(EmailInstitucional))
            .Append(", Activo = ").Append(Activo ? "True" : "False")
            .Append(", UsuarioId = ").Append(DatosEnmascarados.Numero(UsuarioId));
        return true;
    }
}

/// <summary><c>MatriculaDto</c>. <c>Estado</c>: <c>Activa</c> o <c>Retirada</c>.</summary>
public sealed record MatriculaResponse(
    int AsignaturaId,
    int EstudianteId,
    string NumeroCuenta,
    string NombreCompleto,
    string EmailInstitucional,
    string Estado,
    DateTime FechaMatriculaUtc)
{
    /// <summary>Representación segura para logs: número de cuenta, nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("AsignaturaId = ").Append(DatosEnmascarados.Numero(AsignaturaId))
            .Append(", EstudianteId = ").Append(DatosEnmascarados.Numero(EstudianteId))
            .Append(", NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", EmailInstitucional = ").Append(DatosEnmascarados.Email(EmailInstitucional))
            .Append(", Estado = ").Append(Estado)
            .Append(", FechaMatriculaUtc = ").Append(FechaMatriculaUtc.ToString("O", CultureInfo.InvariantCulture));
        return true;
    }
}

/// <summary>Cuerpo de <c>POST</c> y <c>PUT /api/asignaturas</c>. Los textos se recortan al guardarlos.</summary>
public sealed record AsignaturaRequest
{
    /// <summary>Código (máx. 20).</summary>
    [Required(ErrorMessage = "El código es obligatorio.")]
    [MaxLength(20, ErrorMessage = "El código no puede superar 20 caracteres.")]
    public string? Codigo { get; init; }

    /// <summary>Nombre (máx. 150).</summary>
    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [MaxLength(150, ErrorMessage = "El nombre no puede superar 150 caracteres.")]
    public string? Nombre { get; init; }

    /// <summary>Sección (máx. 10).</summary>
    [Required(ErrorMessage = "La sección es obligatoria.")]
    [MaxLength(10, ErrorMessage = "La sección no puede superar 10 caracteres.")]
    public string? Seccion { get; init; }

    /// <summary>Periodo (máx. 20), p. ej. <c>2026-III</c>.</summary>
    [Required(ErrorMessage = "El periodo es obligatorio.")]
    [MaxLength(20, ErrorMessage = "El periodo no puede superar 20 caracteres.")]
    public string? Periodo { get; init; }

    /// <summary>Id del docente (ver <c>GET /api/docentes</c>).</summary>
    [Required(ErrorMessage = "El docente es obligatorio.")]
    [Range(1, int.MaxValue, ErrorMessage = "El docente debe ser un identificador mayor que cero.")]
    public int? DocenteId { get; init; }
}

/// <summary>Cuerpo de <c>PATCH /api/asignaturas/{id}/estado</c>.</summary>
public sealed record EstadoAsignaturaRequest
{
    /// <summary><c>true</c> para activar; <c>false</c> para desactivar.</summary>
    [Required(ErrorMessage = "El campo activa es obligatorio.")]
    public bool? Activa { get; init; }
}

/// <summary>Cuerpo de <c>POST</c> y <c>PUT /api/estudiantes</c>. Los textos se recortan y el correo se guarda en minúsculas.</summary>
public sealed record EstudianteRequest
{
    /// <summary>Número de cuenta (máx. 20).</summary>
    [Required(ErrorMessage = "El número de cuenta es obligatorio.")]
    [MaxLength(20, ErrorMessage = "El número de cuenta no puede superar 20 caracteres.")]
    public string? NumeroCuenta { get; init; }

    /// <summary>Nombre completo (máx. 150).</summary>
    [Required(ErrorMessage = "El nombre completo es obligatorio.")]
    [MaxLength(150, ErrorMessage = "El nombre completo no puede superar 150 caracteres.")]
    public string? NombreCompleto { get; init; }

    /// <summary>Correo institucional (máx. 256).</summary>
    [Required(ErrorMessage = "El correo institucional es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo institucional no tiene un formato válido.")]
    [MaxLength(256, ErrorMessage = "El correo institucional no puede superar 256 caracteres.")]
    public string? EmailInstitucional { get; init; }

    /// <summary>
    /// Representación segura para logs (p. ej. el evento 102 de MVC en nivel Trace): número de cuenta, nombre y
    /// correo enmascarados. Reemplaza al <c>PrintMembers</c> generado del record.
    /// </summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("NumeroCuenta = ").Append(DatosEnmascarados.Texto(NumeroCuenta))
            .Append(", NombreCompleto = ").Append(DatosEnmascarados.Texto(NombreCompleto))
            .Append(", EmailInstitucional = ").Append(DatosEnmascarados.Email(EmailInstitucional));
        return true;
    }
}

/// <summary>Cuerpo de <c>PATCH /api/estudiantes/{id}/estado</c>.</summary>
public sealed record EstadoEstudianteRequest
{
    /// <summary><c>true</c> para activar; <c>false</c> para desactivar (también desactiva su usuario vinculado).</summary>
    [Required(ErrorMessage = "El campo activo es obligatorio.")]
    public bool? Activo { get; init; }
}

/// <summary>Cuerpo de <c>POST /api/asignaturas/{id}/matriculas</c>.</summary>
public sealed record MatricularRequest
{
    /// <summary>Id del estudiante.</summary>
    [Required(ErrorMessage = "El estudiante es obligatorio.")]
    [Range(1, int.MaxValue, ErrorMessage = "El estudiante debe ser un identificador mayor que cero.")]
    public int? EstudianteId { get; init; }
}

/// <summary>Cuerpo de <c>PATCH /api/asignaturas/{id}/matriculas/{estudianteId}</c>.</summary>
public sealed record EstadoMatriculaRequest
{
    /// <summary>Patrón de los estados válidos (distingue mayúsculas).</summary>
    public const string PatronEstado = "^(Activa|Retirada)$";

    /// <summary>Mensaje de error de un estado no válido.</summary>
    public const string MensajeEstadoInvalido = "El estado debe ser 'Activa' o 'Retirada'.";

    /// <summary><c>Activa</c> o <c>Retirada</c>.</summary>
    [Required(ErrorMessage = "El estado es obligatorio.")]
    [RegularExpression(PatronEstado, ErrorMessage = MensajeEstadoInvalido)]
    public string? Estado { get; init; }
}
