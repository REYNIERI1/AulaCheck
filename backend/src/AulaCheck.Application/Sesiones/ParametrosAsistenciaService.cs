using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using Microsoft.Extensions.Logging;

namespace AulaCheck.Application.Sesiones;

/// <summary>Parámetros de asistencia predeterminados de una asignatura (<c>ParametrosAsistenciaDto</c>).</summary>
public sealed record ParametrosAsistencia(int ToleranciaMinutosPredeterminada, decimal PorcentajeMinimoPredeterminado);

/// <summary>
/// Parámetros de asistencia predeterminados de una asignatura. Lectura: Administrador o el Docente de la asignatura
/// (ajena → 404). Escritura: solo Administrador (la API aplica el rol). Cambiarlos no modifica ninguna sesión
/// existente: solo afecta a las que se creen después.
/// </summary>
public sealed partial class ParametrosAsistenciaService(
    IAsignaturasRepository asignaturas,
    IPerfilesAcademicos perfiles,
    IUnidadDeTrabajo unidadDeTrabajo,
    ILogger<ParametrosAsistenciaService> logger)
{
    /// <summary>Parámetros de la asignatura.</summary>
    public async Task<Resultado<ParametrosAsistencia>> ObtenerAsync(int asignaturaId, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var (docenteId, sinAcceso) = await AlcanceLectura.ResolverAsync(solicitante, perfiles, cancellationToken);
        var detalle = !sinAcceso && asignaturaId > 0 ? await asignaturas.ObtenerDetalleAsync(asignaturaId, cancellationToken) : null;
        if (detalle is null || (docenteId is { } propio && detalle.Docente.Id != propio))
        {
            return Resultado<ParametrosAsistencia>.NoEncontrado(AsignaturasService.MensajeNoEncontrada);
        }

        return Resultado<ParametrosAsistencia>.Ok(new ParametrosAsistencia(detalle.ToleranciaMinutosPredeterminada, detalle.PorcentajeMinimoPredeterminado));
    }

    /// <summary>Cambia los parámetros predeterminados (400 → 404).</summary>
    public async Task<Resultado<ParametrosAsistencia>> ActualizarAsync(
        int asignaturaId,
        int toleranciaMinutosPredeterminada,
        decimal porcentajeMinimoPredeterminado,
        CancellationToken cancellationToken = default)
    {
        // 400 con las reglas del dominio, antes de buscar la asignatura.
        try
        {
            new Asignatura("X", "X", "X", "X", 1).ConfigurarParametrosAsistencia(toleranciaMinutosPredeterminada, porcentajeMinimoPredeterminado);
        }
        catch (ArgumentException ex)
        {
            return Resultado<ParametrosAsistencia>.Validacion(ex);
        }

        var asignatura = asignaturaId > 0 ? await asignaturas.ObtenerAsync(asignaturaId, cancellationToken) : null;
        if (asignatura is null)
        {
            return Resultado<ParametrosAsistencia>.NoEncontrado(AsignaturasService.MensajeNoEncontrada);
        }

        asignatura.ConfigurarParametrosAsistencia(toleranciaMinutosPredeterminada, porcentajeMinimoPredeterminado);
        if (await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken) != ResultadoGuardado.Guardado)
        {
            // Solo cambian dos valores ya validados: un rechazo significa que la fila ya no existe.
            return Resultado<ParametrosAsistencia>.NoEncontrado(AsignaturasService.MensajeNoEncontrada);
        }

        LogParametrosActualizados(logger, asignaturaId);
        return Resultado<ParametrosAsistencia>.Ok(new ParametrosAsistencia(asignatura.ToleranciaMinutosPredeterminada, asignatura.PorcentajeMinimoPredeterminado));
    }

    [LoggerMessage(EventId = 6101, Level = LogLevel.Information, Message = "Parametros de asistencia actualizados. AsignaturaId={AsignaturaId}")]
    private static partial void LogParametrosActualizados(ILogger logger, int asignaturaId);
}
