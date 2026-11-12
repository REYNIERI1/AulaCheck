using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace AulaCheck.Application.Academico;

/// <summary>
/// Matrículas de una asignatura. Las escrituras las autoriza la API (solo Administrador). Las matrículas no se borran:
/// se retiran y se reactivan, para conservar el historial.
/// </summary>
public sealed partial class MatriculasService(
    IMatriculasRepository matriculas,
    IAsignaturasRepository asignaturas,
    IEstudiantesRepository estudiantes,
    IPerfilesAcademicos perfiles,
    IUnidadDeTrabajo unidadDeTrabajo,
    TimeProvider timeProvider,
    ILogger<MatriculasService> logger)
{
    /// <summary>Mensaje del 404 de la matrícula.</summary>
    public const string MensajeMatriculaNoEncontrada = "El estudiante no está matriculado en esta asignatura.";

    /// <summary>Mensaje del 409 por matrícula activa existente.</summary>
    public const string MensajeYaMatriculado = "El estudiante ya tiene una matrícula activa en esta asignatura.";

    /// <summary>Mensaje del 422 por asignatura inactiva.</summary>
    public const string MensajeAsignaturaInactiva = "La asignatura está inactiva y no admite matrículas.";

    /// <summary>Mensaje del 422 por estudiante inactivo.</summary>
    public const string MensajeEstudianteInactivo = "El estudiante está inactivo y no se puede matricular.";

    /// <summary>
    /// Matrículas de la asignatura, opcionalmente filtradas por estado. Para un Docente, una asignatura ajena se trata
    /// como inexistente.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<MatriculaDetalle>>> ListarAsync(
        int asignaturaId,
        EstadoMatricula? estado,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        var (docenteId, sinAcceso) = await AlcanceLectura.ResolverAsync(solicitante, perfiles, cancellationToken);
        var asignatura = sinAcceso || asignaturaId <= 0 ? null : await asignaturas.ObtenerEstadoAsync(asignaturaId, cancellationToken);
        if (asignatura is null || (docenteId is { } propio && asignatura.DocenteId != propio))
        {
            return Resultado<IReadOnlyList<MatriculaDetalle>>.NoEncontrado(AsignaturasService.MensajeNoEncontrada);
        }

        var lista = await matriculas.ListarPorAsignaturaAsync(asignaturaId, estado, cancellationToken);
        return Resultado<IReadOnlyList<MatriculaDetalle>>.Ok(lista);
    }

    /// <summary>
    /// Matricula a un estudiante. Si ya tenía una matrícula retirada, la reactiva (resultado <see cref="TipoResultado.Ok"/>);
    /// si es nueva, la crea (<see cref="TipoResultado.Creado"/>). Exige que la asignatura y el estudiante estén activos.
    /// </summary>
    public async Task<Resultado<MatriculaDetalle>> MatricularAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken = default)
    {
        var comprobacion = await ComprobarParticipantesAsync(asignaturaId, estudianteId, cancellationToken);
        if (comprobacion is not null)
        {
            return comprobacion;
        }

        var existente = await matriculas.ObtenerAsync(asignaturaId, estudianteId, cancellationToken);
        if (existente is not null)
        {
            if (existente.Estado == EstadoMatricula.Activa)
            {
                return Resultado<MatriculaDetalle>.Conflicto(MensajeYaMatriculado);
            }

            existente.Reactivar();
            var reactivacion = await GuardarAsync(asignaturaId, estudianteId, cancellationToken);
            if (reactivacion is not null)
            {
                return reactivacion;
            }

            LogMatriculaReactivada(logger, asignaturaId, estudianteId);
            return await DetalleAsync(asignaturaId, estudianteId, creado: false, cancellationToken);
        }

        matriculas.Agregar(new Matricula(asignaturaId, estudianteId, timeProvider.GetUtcNow().UtcDateTime));
        var alta = await GuardarAsync(asignaturaId, estudianteId, cancellationToken);
        if (alta is not null)
        {
            return alta;
        }

        LogMatriculaCreada(logger, asignaturaId, estudianteId);
        return await DetalleAsync(asignaturaId, estudianteId, creado: true, cancellationToken);
    }

    /// <summary>
    /// Retira o reactiva una matrícula existente. Es idempotente. Reactivar exige que la asignatura y el estudiante
    /// estén activos; retirar se permite siempre.
    /// </summary>
    public async Task<Resultado<MatriculaDetalle>> CambiarEstadoAsync(
        int asignaturaId,
        int estudianteId,
        EstadoMatricula estado,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(estado))
        {
            return Resultado<MatriculaDetalle>.Validacion(new Dictionary<string, string[]>
            {
                ["Estado"] = ["El estado debe ser 'Activa' o 'Retirada'."],
            });
        }

        if (asignaturaId <= 0 || await asignaturas.ObtenerEstadoAsync(asignaturaId, cancellationToken) is null)
        {
            return Resultado<MatriculaDetalle>.NoEncontrado(AsignaturasService.MensajeNoEncontrada);
        }

        var matricula = estudianteId > 0 ? await matriculas.ObtenerAsync(asignaturaId, estudianteId, cancellationToken) : null;
        if (matricula is null)
        {
            return Resultado<MatriculaDetalle>.NoEncontrado(MensajeMatriculaNoEncontrada);
        }

        if (estado == EstadoMatricula.Activa && matricula.Estado != EstadoMatricula.Activa)
        {
            var comprobacion = await ComprobarParticipantesAsync(asignaturaId, estudianteId, cancellationToken);
            if (comprobacion is not null)
            {
                return comprobacion;
            }
        }

        matricula.CambiarEstado(estado);
        var rechazo = await GuardarAsync(asignaturaId, estudianteId, cancellationToken);
        if (rechazo is not null)
        {
            return rechazo;
        }

        LogEstadoMatricula(logger, asignaturaId, estudianteId, estado);
        return await DetalleAsync(asignaturaId, estudianteId, creado: false, cancellationToken);
    }

    /// <summary>Asignatura y estudiante existentes (404) y activos (422).</summary>
    private async Task<Resultado<MatriculaDetalle>?> ComprobarParticipantesAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken)
    {
        var asignatura = asignaturaId > 0 ? await asignaturas.ObtenerEstadoAsync(asignaturaId, cancellationToken) : null;
        if (asignatura is null)
        {
            return Resultado<MatriculaDetalle>.NoEncontrado(AsignaturasService.MensajeNoEncontrada);
        }

        var estudianteActivo = estudianteId > 0 ? await estudiantes.ObtenerActivoAsync(estudianteId, cancellationToken) : null;
        if (estudianteActivo is null)
        {
            return Resultado<MatriculaDetalle>.NoEncontrado(EstudiantesService.MensajeNoEncontrado);
        }

        if (!asignatura.Activa)
        {
            return Resultado<MatriculaDetalle>.NoProcesable(MensajeAsignaturaInactiva);
        }

        if (estudianteActivo is false)
        {
            return Resultado<MatriculaDetalle>.NoProcesable(MensajeEstudianteInactivo);
        }

        return null;
    }

    /// <summary>Guarda y traduce las violaciones de restricciones de una petición simultánea.</summary>
    private async Task<Resultado<MatriculaDetalle>?> GuardarAsync(int asignaturaId, int estudianteId, CancellationToken cancellationToken)
    {
        return await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken) switch
        {
            ResultadoGuardado.Guardado => null,

            // Otra petición simultánea creó la misma matrícula (índice único AsignaturaId + EstudianteId).
            ResultadoGuardado.Duplicado => Resultado<MatriculaDetalle>.Conflicto(MensajeYaMatriculado),

            // La asignatura o el estudiante se borraron entre la comprobación y el guardado.
            _ => await ComprobarParticipantesAsync(asignaturaId, estudianteId, cancellationToken)
                ?? Resultado<MatriculaDetalle>.NoEncontrado(MensajeMatriculaNoEncontrada),
        };
    }

    private async Task<Resultado<MatriculaDetalle>> DetalleAsync(int asignaturaId, int estudianteId, bool creado, CancellationToken cancellationToken)
    {
        var detalle = await matriculas.ObtenerDetalleAsync(asignaturaId, estudianteId, cancellationToken);
        if (detalle is null)
        {
            return Resultado<MatriculaDetalle>.NoEncontrado(MensajeMatriculaNoEncontrada);
        }

        return creado ? Resultado<MatriculaDetalle>.Creado(detalle) : Resultado<MatriculaDetalle>.Ok(detalle);
    }

    [LoggerMessage(EventId = 2201, Level = LogLevel.Information, Message = "Matrícula creada. AsignaturaId={AsignaturaId}, EstudianteId={EstudianteId}")]
    private static partial void LogMatriculaCreada(ILogger logger, int asignaturaId, int estudianteId);

    [LoggerMessage(EventId = 2202, Level = LogLevel.Information, Message = "Matrícula reactivada. AsignaturaId={AsignaturaId}, EstudianteId={EstudianteId}")]
    private static partial void LogMatriculaReactivada(ILogger logger, int asignaturaId, int estudianteId);

    [LoggerMessage(EventId = 2203, Level = LogLevel.Information, Message = "Estado de matrícula cambiado. AsignaturaId={AsignaturaId}, EstudianteId={EstudianteId}, Estado={Estado}")]
    private static partial void LogEstadoMatricula(ILogger logger, int asignaturaId, int estudianteId, EstadoMatricula estado);
}
