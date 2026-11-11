namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Consultas de solo lectura de los perfiles académicos de un usuario (por <c>UsuarioId</c>).</summary>
public interface IPerfilesAcademicos
{
    /// <summary>Perfil de docente del usuario, o <c>null</c> si no tiene.</summary>
    Task<PerfilDocente?> ObtenerDocentePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default);

    /// <summary>Ficha de estudiante del usuario, o <c>null</c> si no tiene.</summary>
    Task<PerfilEstudiante?> ObtenerEstudiantePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default);
}

/// <summary>Perfil de docente.</summary>
public sealed record PerfilDocente(int Id, string CodigoEmpleado, string? Departamento);

/// <summary>Ficha de estudiante.</summary>
public sealed record PerfilEstudiante(int Id, string NumeroCuenta, string EmailInstitucional);
