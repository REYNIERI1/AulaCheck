using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Zoom;

/// <summary>
/// Extensión para reuniones REALES (p. ej. <c>JitsiJaaS</c>): el registro de la reunión no depende del simulador.
/// El simulador de Zoom sigue siendo el proveedor predeterminado de <see cref="CrearReunionAsync"/>.
/// </summary>
public sealed partial class IngestaZoomService
{
    /// <summary>
    /// Registra la reunión de la sesión con el proveedor e identificador indicados (solo en <c>Programada</c> o
    /// <c>EnCurso</c>; una sesión tiene una sola reunión). Misma autorización y orden de errores que
    /// <see cref="CrearReunionAsync"/>.
    /// </summary>
    public async Task<Resultado<ReunionResumen>> CrearReunionConProveedorAsync(
        int sesionId, string proveedor, string idReunionExterna, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        ArgumentException.ThrowIfNullOrWhiteSpace(proveedor);

        if (!CodigosZoom.IdExternoValido(idReunionExterna))
        {
            return Validacion<ReunionResumen>("IdReunionExterna", MensajeIdExternoInvalido("identificador de la reunión"));
        }

        var sesion = await SesionGestionableAsync(sesionId, solicitante, cancellationToken);
        if (sesion is null)
        {
            return Resultado<ReunionResumen>.NoEncontrado(MensajeSesionNoEncontrada);
        }

        if (sesion.Estado is not (EstadoSesion.Programada or EstadoSesion.EnCurso))
        {
            return SesionNoActiva<ReunionResumen>(sesion.Estado, "solo se puede registrar la reunión de una sesión programada o en curso");
        }

        var ejecutada = await ejecucion.EjecutarAsync(
            CodigosZoom.RecursoBloqueo(sesionId),
            EsperaBloqueo,
            async ct =>
            {
                var creada = await CrearReunionEnBloqueoAsync(sesionId, proveedor, idReunionExterna, ct);
                return new TrabajoExclusivo<Resultado<int>>(creada.EsCorrecto, creada);
            },
            cancellationToken);

        if (Concurrente<int, ReunionResumen>(ejecutada, out _) is { } rechazo)
        {
            return rechazo;
        }

        var reunion = await repositorio.ObtenerReunionDeSesionAsync(sesionId, cancellationToken);
        if (reunion is null)
        {
            return Resultado<ReunionResumen>.NoEncontrado(MensajeReunionNoEncontrada);
        }

        LogReunionCreada(logger, sesionId, reunion.Id);
        return Resultado<ReunionResumen>.Creado(reunion);
    }
}
