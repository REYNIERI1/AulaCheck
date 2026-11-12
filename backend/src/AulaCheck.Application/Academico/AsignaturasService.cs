using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using Microsoft.Extensions.Logging;

namespace AulaCheck.Application.Academico;

/// <summary>Datos de una asignatura para crearla o actualizarla.</summary>
public sealed record DatosAsignatura(string Codigo, string Nombre, string Seccion, string Periodo, int DocenteId);

/// <summary>Consulta del listado de asignaturas.</summary>
public sealed record ConsultaAsignaturas(int NumeroPagina, int Tamano, string? Buscar, string? Periodo, bool? Activa);

/// <summary>
/// Gestión de asignaturas. Las escrituras las autoriza la API (solo Administrador); las lecturas se limitan aquí a las
/// asignaturas del docente cuando el solicitante es Docente (una asignatura ajena se trata como inexistente).
/// </summary>
public sealed partial class AsignaturasService(
    IAsignaturasRepository asignaturas,
    IPerfilesAcademicos perfiles,
    IUnidadDeTrabajo unidadDeTrabajo,
    ILogger<AsignaturasService> logger)
{
    /// <summary>Mensaje del 404.</summary>
    public const string MensajeNoEncontrada = "La asignatura no existe.";

    /// <summary>Mensaje del 422 por docente inexistente.</summary>
    public const string MensajeDocenteInexistente = "El docente indicado no existe.";

    /// <summary>Listado paginado: todas para el Administrador; solo las suyas para un Docente.</summary>
    public async Task<Pagina<AsignaturaDetalle>> ListarAsync(
        ConsultaAsignaturas consulta,
        Solicitante solicitante,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var (docenteId, sinAcceso) = await AlcanceLectura.ResolverAsync(solicitante, perfiles, cancellationToken);
        if (sinAcceso)
        {
            return Pagina<AsignaturaDetalle>.Vacia(consulta.NumeroPagina, consulta.Tamano);
        }

        var periodo = string.IsNullOrWhiteSpace(consulta.Periodo) ? null : consulta.Periodo.Trim();
        var filtro = new FiltroAsignaturas(
            consulta.NumeroPagina,
            consulta.Tamano,
            Paginacion.NormalizarBusqueda(consulta.Buscar),
            periodo,
            consulta.Activa,
            docenteId);
        return await asignaturas.ListarAsync(filtro, cancellationToken);
    }

    /// <summary>Detalle de una asignatura. Para un Docente, una asignatura ajena responde como inexistente.</summary>
    public async Task<Resultado<AsignaturaDetalle>> ObtenerAsync(int id, Solicitante solicitante, CancellationToken cancellationToken = default)
    {
        var (docenteId, sinAcceso) = await AlcanceLectura.ResolverAsync(solicitante, perfiles, cancellationToken);
        if (sinAcceso || id <= 0)
        {
            return Resultado<AsignaturaDetalle>.NoEncontrado(MensajeNoEncontrada);
        }

        var detalle = await asignaturas.ObtenerDetalleAsync(id, cancellationToken);
        return detalle is null || (docenteId is { } propio && detalle.Docente.Id != propio)
            ? Resultado<AsignaturaDetalle>.NoEncontrado(MensajeNoEncontrada)
            : Resultado<AsignaturaDetalle>.Ok(detalle);
    }

    /// <summary>Crea una asignatura activa.</summary>
    public async Task<Resultado<AsignaturaDetalle>> CrearAsync(DatosAsignatura datos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        Asignatura asignatura;
        try
        {
            asignatura = new Asignatura(datos.Codigo, datos.Nombre, datos.Seccion, datos.Periodo, datos.DocenteId);
        }
        catch (ArgumentException ex)
        {
            return Resultado<AsignaturaDetalle>.Validacion(ex);
        }

        var rechazo = await ComprobarAsync(asignatura, excluirId: null, cancellationToken);
        if (rechazo is not null)
        {
            return rechazo;
        }

        asignaturas.Agregar(asignatura);
        var guardado = await GuardarAsync(asignatura, excluirId: null, cancellationToken);
        if (guardado is not null)
        {
            return guardado;
        }

        LogAsignaturaCreada(logger, asignatura.Id);
        return await DetalleAsync(asignatura.Id, creado: true, cancellationToken);
    }

    /// <summary>Actualiza los datos de una asignatura (no cambia su estado).</summary>
    public async Task<Resultado<AsignaturaDetalle>> ActualizarAsync(int id, DatosAsignatura datos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var asignatura = id > 0 ? await asignaturas.ObtenerAsync(id, cancellationToken) : null;
        if (asignatura is null)
        {
            return Resultado<AsignaturaDetalle>.NoEncontrado(MensajeNoEncontrada);
        }

        try
        {
            asignatura.Actualizar(datos.Codigo, datos.Nombre, datos.Seccion, datos.Periodo, datos.DocenteId);
        }
        catch (ArgumentException ex)
        {
            return Resultado<AsignaturaDetalle>.Validacion(ex);
        }

        // Si se rechaza, los cambios en memoria no se guardan: el contexto se descarta al terminar la petición.
        var rechazo = await ComprobarAsync(asignatura, excluirId: id, cancellationToken);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var guardado = await GuardarAsync(asignatura, excluirId: id, cancellationToken);
        if (guardado is not null)
        {
            return guardado;
        }

        LogAsignaturaActualizada(logger, id);
        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    /// <summary>Activa o desactiva una asignatura. Es idempotente.</summary>
    public async Task<Resultado<AsignaturaDetalle>> CambiarEstadoAsync(int id, bool activa, CancellationToken cancellationToken = default)
    {
        var asignatura = id > 0 ? await asignaturas.ObtenerAsync(id, cancellationToken) : null;
        if (asignatura is null)
        {
            return Resultado<AsignaturaDetalle>.NoEncontrado(MensajeNoEncontrada);
        }

        asignatura.CambiarEstado(activa);
        if (await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken) != ResultadoGuardado.Guardado)
        {
            // Solo cambia un booleano: una violación de restricción significa que la fila ya no existe.
            return Resultado<AsignaturaDetalle>.NoEncontrado(MensajeNoEncontrada);
        }

        LogEstadoAsignatura(logger, id, activa);
        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    /// <summary>
    /// Borra físicamente una asignatura sin dependencias. Si tiene matrículas, sesiones o vínculos externos,
    /// responde con un conflicto que sugiere desactivarla.
    /// </summary>
    public async Task<Resultado<Vacio>> EliminarAsync(int id, CancellationToken cancellationToken = default)
    {
        var asignatura = id > 0 ? await asignaturas.ObtenerAsync(id, cancellationToken) : null;
        if (asignatura is null)
        {
            return Resultado<Vacio>.NoEncontrado(MensajeNoEncontrada);
        }

        var dependencias = await asignaturas.ObtenerDependenciasAsync(id, cancellationToken);
        if (dependencias.Alguna)
        {
            return Resultado<Vacio>.Conflicto(MensajeDependencias(dependencias));
        }

        asignaturas.Eliminar(asignatura);
        switch (await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken))
        {
            case ResultadoGuardado.Guardado:
                break;
            case ResultadoGuardado.RegistroInexistente:
                // Otra petición la borró a la vez.
                return Resultado<Vacio>.NoEncontrado(MensajeNoEncontrada);
            default:
                // Carrera: se creó una dependencia entre la comprobación y el borrado (la FK lo impidió).
                return Resultado<Vacio>.Conflicto(MensajeDependencias(await asignaturas.ObtenerDependenciasAsync(id, cancellationToken)));
        }

        LogAsignaturaEliminada(logger, id);
        return Resultado<Vacio>.Ok(Vacio.Valor);
    }

    private static string MensajeDuplicado(Asignatura a)
        => $"Ya existe una asignatura con el código '{a.Codigo}', la sección '{a.Seccion}' y el periodo '{a.Periodo}'.";

    private static string MensajeDependencias(DependenciasAsignatura d)
    {
        var motivos = new List<string>();
        if (d.Matriculas)
        {
            motivos.Add("matrículas");
        }

        if (d.Sesiones)
        {
            motivos.Add("sesiones de clase");
        }

        if (d.VinculosExternos)
        {
            motivos.Add("vínculos con fuentes externas");
        }

        var lista = motivos.Count == 0 ? "registros relacionados" : string.Join(", ", motivos);
        return $"No se puede eliminar la asignatura porque tiene {lista}. Desactívela en su lugar.";
    }

    /// <summary>Docente existente (422) y combinación código + sección + periodo libre (409).</summary>
    private async Task<Resultado<AsignaturaDetalle>?> ComprobarAsync(Asignatura asignatura, int? excluirId, CancellationToken cancellationToken)
    {
        if (!await asignaturas.ExisteDocenteAsync(asignatura.DocenteId, cancellationToken))
        {
            return Resultado<AsignaturaDetalle>.NoProcesable(MensajeDocenteInexistente);
        }

        if (await asignaturas.ExisteDuplicadoAsync(asignatura.Codigo, asignatura.Seccion, asignatura.Periodo, excluirId, cancellationToken))
        {
            return Resultado<AsignaturaDetalle>.Conflicto(MensajeDuplicado(asignatura));
        }

        return null;
    }

    /// <summary>Guarda y traduce las violaciones de restricciones de una petición simultánea.</summary>
    private async Task<Resultado<AsignaturaDetalle>?> GuardarAsync(Asignatura asignatura, int? excluirId, CancellationToken cancellationToken)
    {
        // Se calcula antes de guardar: si falla, el contexto se limpia.
        var mensajeDuplicado = MensajeDuplicado(asignatura);

        switch (await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken))
        {
            case ResultadoGuardado.Guardado:
                return null;
            case ResultadoGuardado.Duplicado:
                return Resultado<AsignaturaDetalle>.Conflicto(mensajeDuplicado);
            default:
                // FK: el docente se borró entre la comprobación y el guardado.
                return excluirId is { } id && await asignaturas.ObtenerEstadoAsync(id, cancellationToken) is null
                    ? Resultado<AsignaturaDetalle>.NoEncontrado(MensajeNoEncontrada)
                    : Resultado<AsignaturaDetalle>.NoProcesable(MensajeDocenteInexistente);
        }
    }

    private async Task<Resultado<AsignaturaDetalle>> DetalleAsync(int id, bool creado, CancellationToken cancellationToken)
    {
        var detalle = await asignaturas.ObtenerDetalleAsync(id, cancellationToken);
        if (detalle is null)
        {
            return Resultado<AsignaturaDetalle>.NoEncontrado(MensajeNoEncontrada);
        }

        return creado ? Resultado<AsignaturaDetalle>.Creado(detalle) : Resultado<AsignaturaDetalle>.Ok(detalle);
    }

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "Asignatura creada. AsignaturaId={AsignaturaId}")]
    private static partial void LogAsignaturaCreada(ILogger logger, int asignaturaId);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Asignatura actualizada. AsignaturaId={AsignaturaId}")]
    private static partial void LogAsignaturaActualizada(ILogger logger, int asignaturaId);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Information, Message = "Estado de asignatura cambiado. AsignaturaId={AsignaturaId}, Activa={Activa}")]
    private static partial void LogEstadoAsignatura(ILogger logger, int asignaturaId, bool activa);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Information, Message = "Asignatura eliminada. AsignaturaId={AsignaturaId}")]
    private static partial void LogAsignaturaEliminada(ILogger logger, int asignaturaId);
}
