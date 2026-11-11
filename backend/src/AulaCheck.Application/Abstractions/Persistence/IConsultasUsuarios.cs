namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Consultas de solo lectura de usuarios. Nunca exponen el hash de la contraseña.</summary>
public interface IConsultasUsuarios
{
    /// <summary>Lista todos los usuarios, ordenados por Id.</summary>
    Task<IReadOnlyList<UsuarioResumen>> ListarAsync(CancellationToken cancellationToken = default);
}

/// <summary>Datos públicos de un usuario. Las fechas están en UTC (<see cref="DateTimeKind.Utc"/>).</summary>
public sealed record UsuarioResumen(
    int Id,
    string Email,
    string NombreCompleto,
    string Rol,
    bool Activo,
    DateTime? UltimoAccesoUtc);
