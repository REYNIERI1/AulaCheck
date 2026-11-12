using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Sesiones;

/// <summary>Consulta del listado global de auditoría (fechas UTC: <c>desde ≤ fecha &lt; hasta</c>).</summary>
public sealed record ConsultaAuditoriaSesiones(
    int NumeroPagina,
    int Tamano,
    int? AsignaturaId,
    int? SesionId,
    int? UsuarioId,
    AccionAuditoriaSesion? Accion,
    DateTime? DesdeUtc,
    DateTime? HastaUtc);

/// <summary>
/// Consultas de la auditoría de sesiones. La de una sesión: Administrador o el Docente de la asignatura (ajena → 404).
/// La global: solo Administrador (la API aplica el rol).
/// </summary>
public sealed class AuditoriaSesionesService(
    ISesionesClaseRepository sesiones,
    IAuditoriaSesionesRepository auditoria,
    IPerfilesAcademicos perfiles)
{
    /// <summary>Auditoría de una sesión, de la más antigua a la más reciente.</summary>
    public async Task<Resultado<IReadOnlyList<AuditoriaSesionDetalle>>> ListarDeSesionAsync(
        int sesionId,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        var acceso = sesionId > 0 ? await sesiones.ObtenerAccesoAsync(sesionId, cancellationToken) : null;
        if (acceso is null || !await EsAdministradorODocenteAsync(solicitante, acceso.DocenteId, cancellationToken))
        {
            return Resultado<IReadOnlyList<AuditoriaSesionDetalle>>.NoEncontrado(SesionesClaseService.MensajeSesionNoEncontrada);
        }

        return Resultado<IReadOnlyList<AuditoriaSesionDetalle>>.Ok(await auditoria.ListarPorSesionAsync(sesionId, cancellationToken));
    }

    /// <summary>Listado global paginado, de la más reciente a la más antigua.</summary>
    public Task<Pagina<AuditoriaSesionDetalle>> ListarAsync(ConsultaAuditoriaSesiones consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        return auditoria.ListarAsync(
            new FiltroAuditoriaSesiones(
                consulta.NumeroPagina,
                consulta.Tamano,
                consulta.AsignaturaId,
                consulta.SesionId,
                consulta.UsuarioId,
                consulta.Accion,
                consulta.DesdeUtc,
                consulta.HastaUtc),
            cancellationToken);
    }

    private async Task<bool> EsAdministradorODocenteAsync(Solicitante solicitante, int docenteId, CancellationToken ct)
    {
        var (propio, sinAcceso) = await AlcanceLectura.ResolverAsync(solicitante, perfiles, ct);
        return !sinAcceso && (propio is null || propio == docenteId);
    }
}
