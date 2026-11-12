using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Academico;

/// <summary>Usuario autenticado que hace la petición (claims <c>sub</c> y <c>role</c>).</summary>
/// <param name="UsuarioId">Id del usuario.</param>
/// <param name="Rol">Rol del usuario.</param>
public sealed record Solicitante(int UsuarioId, RolUsuario Rol)
{
    /// <summary>Indica si es Administrador (ve todo).</summary>
    public bool EsAdministrador => Rol == RolUsuario.Administrador;
}

/// <summary>Resolución del alcance de lectura de un solicitante sobre las asignaturas.</summary>
internal static class AlcanceLectura
{
    /// <summary>
    /// Devuelve el Id del docente al que se limita la lectura: <c>null</c> para el Administrador (sin límite) y, para
    /// un Docente, el Id de su perfil. <c>SinAcceso</c> es <c>true</c> si no puede ver ninguna asignatura
    /// (Docente sin perfil, u otro rol).
    /// </summary>
    public static async Task<(int? DocenteId, bool SinAcceso)> ResolverAsync(
        Solicitante solicitante,
        IPerfilesAcademicos perfiles,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        if (solicitante.EsAdministrador)
        {
            return (null, false);
        }

        if (solicitante.Rol != RolUsuario.Docente)
        {
            return (null, true);
        }

        var docente = await perfiles.ObtenerDocentePorUsuarioIdAsync(solicitante.UsuarioId, cancellationToken);
        return docente is null ? (null, true) : (docente.Id, false);
    }
}
