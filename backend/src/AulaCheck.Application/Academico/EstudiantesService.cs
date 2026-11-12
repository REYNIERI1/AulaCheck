using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Academico;
using Microsoft.Extensions.Logging;

namespace AulaCheck.Application.Academico;

/// <summary>Datos de la ficha de un estudiante para crearla o actualizarla.</summary>
public sealed record DatosEstudiante(string NumeroCuenta, string NombreCompleto, string EmailInstitucional);

/// <summary>Consulta del listado de estudiantes.</summary>
public sealed record ConsultaEstudiantes(int NumeroPagina, int Tamano, string? Buscar, bool? Activo);

/// <summary>
/// Gestión de las fichas académicas de los estudiantes (solo Administrador; la API lo autoriza). No crea cuentas de
/// usuario ni contraseñas.
/// </summary>
public sealed partial class EstudiantesService(
    IEstudiantesRepository estudiantes,
    IUnidadDeTrabajo unidadDeTrabajo,
    ILogger<EstudiantesService> logger)
{
    /// <summary>Mensaje del 404.</summary>
    public const string MensajeNoEncontrado = "El estudiante no existe.";

    /// <summary>Listado paginado.</summary>
    public Task<Pagina<EstudianteDetalle>> ListarAsync(ConsultaEstudiantes consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var filtro = new FiltroEstudiantes(
            consulta.NumeroPagina,
            consulta.Tamano,
            Paginacion.NormalizarBusqueda(consulta.Buscar),
            consulta.Activo);
        return estudiantes.ListarAsync(filtro, cancellationToken);
    }

    /// <summary>Detalle de un estudiante.</summary>
    public async Task<Resultado<EstudianteDetalle>> ObtenerAsync(int id, CancellationToken cancellationToken = default)
    {
        var detalle = id > 0 ? await estudiantes.ObtenerDetalleAsync(id, cancellationToken) : null;
        return detalle is null
            ? Resultado<EstudianteDetalle>.NoEncontrado(MensajeNoEncontrado)
            : Resultado<EstudianteDetalle>.Ok(detalle);
    }

    /// <summary>Crea la ficha de un estudiante activo, sin usuario vinculado.</summary>
    public async Task<Resultado<EstudianteDetalle>> CrearAsync(DatosEstudiante datos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        Estudiante estudiante;
        try
        {
            estudiante = new Estudiante(datos.NumeroCuenta, datos.NombreCompleto, datos.EmailInstitucional);
        }
        catch (ArgumentException ex)
        {
            return Resultado<EstudianteDetalle>.Validacion(ex);
        }

        var conflicto = await BuscarDuplicadoAsync(estudiante.NumeroCuenta, estudiante.EmailInstitucional, excluirId: null, cancellationToken);
        if (conflicto is not null)
        {
            return Resultado<EstudianteDetalle>.Conflicto(conflicto);
        }

        estudiantes.Agregar(estudiante);
        var rechazo = await GuardarAsync(estudiante, excluirId: null, cancellationToken);
        if (rechazo is not null)
        {
            return rechazo;
        }

        LogEstudianteCreado(logger, estudiante.Id);
        return await DetalleAsync(estudiante.Id, creado: true, cancellationToken);
    }

    /// <summary>Actualiza los datos de la ficha (no cambia el estado ni el usuario vinculado).</summary>
    public async Task<Resultado<EstudianteDetalle>> ActualizarAsync(int id, DatosEstudiante datos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var estudiante = id > 0 ? await estudiantes.ObtenerConUsuarioAsync(id, cancellationToken) : null;
        if (estudiante is null)
        {
            return Resultado<EstudianteDetalle>.NoEncontrado(MensajeNoEncontrado);
        }

        try
        {
            estudiante.ActualizarDatos(datos.NumeroCuenta, datos.NombreCompleto, datos.EmailInstitucional);
        }
        catch (ArgumentException ex)
        {
            return Resultado<EstudianteDetalle>.Validacion(ex);
        }

        // Si se rechaza, los cambios en memoria no se guardan: el contexto se descarta al terminar la petición.
        var conflicto = await BuscarDuplicadoAsync(estudiante.NumeroCuenta, estudiante.EmailInstitucional, excluirId: id, cancellationToken);
        if (conflicto is not null)
        {
            return Resultado<EstudianteDetalle>.Conflicto(conflicto);
        }

        var rechazo = await GuardarAsync(estudiante, excluirId: id, cancellationToken);
        if (rechazo is not null)
        {
            return rechazo;
        }

        LogEstudianteActualizado(logger, id);
        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    /// <summary>
    /// Activa o desactiva al estudiante. Si tiene usuario vinculado, también lo activa o desactiva, en la MISMA
    /// transacción (un único guardado): al desactivarlo, sus tokens dejan de servir en la siguiente petición.
    /// </summary>
    public async Task<Resultado<EstudianteDetalle>> CambiarEstadoAsync(int id, bool activo, CancellationToken cancellationToken = default)
    {
        var estudiante = id > 0 ? await estudiantes.ObtenerConUsuarioAsync(id, cancellationToken) : null;
        if (estudiante is null)
        {
            return Resultado<EstudianteDetalle>.NoEncontrado(MensajeNoEncontrado);
        }

        estudiante.CambiarEstado(activo);
        if (await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken) != ResultadoGuardado.Guardado)
        {
            // Solo cambian booleanos: una violación de restricción significa que la fila ya no existe.
            return Resultado<EstudianteDetalle>.NoEncontrado(MensajeNoEncontrado);
        }

        LogEstadoEstudiante(logger, id, activo, estudiante.UsuarioId);
        return await DetalleAsync(id, creado: false, cancellationToken);
    }

    /// <summary>
    /// Borra físicamente la ficha si no tiene dependencias (matrículas, participaciones, asistencias, eventos de
    /// reuniones, vínculos externos ni usuario vinculado). Si las tiene, responde con un conflicto que sugiere
    /// desactivarlo.
    /// </summary>
    public async Task<Resultado<Vacio>> EliminarAsync(int id, CancellationToken cancellationToken = default)
    {
        var estudiante = id > 0 ? await estudiantes.ObtenerConUsuarioAsync(id, cancellationToken) : null;
        if (estudiante is null)
        {
            return Resultado<Vacio>.NoEncontrado(MensajeNoEncontrado);
        }

        var dependencias = await estudiantes.ObtenerDependenciasAsync(id, cancellationToken);
        if (dependencias.Alguna)
        {
            return Resultado<Vacio>.Conflicto(MensajeDependencias(dependencias));
        }

        estudiantes.Eliminar(estudiante);
        switch (await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken))
        {
            case ResultadoGuardado.Guardado:
                break;
            case ResultadoGuardado.RegistroInexistente:
                // Otra petición lo borró a la vez.
                return Resultado<Vacio>.NoEncontrado(MensajeNoEncontrado);
            default:
                // Carrera: se creó una dependencia entre la comprobación y el borrado (la FK lo impidió).
                return Resultado<Vacio>.Conflicto(MensajeDependencias(await estudiantes.ObtenerDependenciasAsync(id, cancellationToken)));
        }

        LogEstudianteEliminado(logger, id);
        return Resultado<Vacio>.Ok(Vacio.Valor);
    }

    private static string MensajeDependencias(DependenciasEstudiante d)
    {
        var motivos = new List<string>();
        if (d.Matriculas)
        {
            motivos.Add("matrículas");
        }

        if (d.Participaciones)
        {
            motivos.Add("participaciones");
        }

        if (d.Asistencias)
        {
            motivos.Add("asistencias");
        }

        if (d.EventosParticipante)
        {
            motivos.Add("eventos de reuniones virtuales");
        }

        if (d.VinculosExternos)
        {
            motivos.Add("vínculos con fuentes externas");
        }

        if (d.UsuarioVinculado)
        {
            motivos.Add("un usuario vinculado");
        }

        var lista = motivos.Count == 0 ? "registros relacionados" : string.Join(", ", motivos);
        return $"No se puede eliminar el estudiante porque tiene {lista}. Desactívelo en su lugar.";
    }

    /// <summary>Mensaje del 409 si el número de cuenta o el correo ya pertenecen a otro estudiante; si no, <c>null</c>.</summary>
    private async Task<string?> BuscarDuplicadoAsync(string numeroCuenta, string email, int? excluirId, CancellationToken cancellationToken)
    {
        if (await estudiantes.ExisteNumeroCuentaAsync(numeroCuenta, excluirId, cancellationToken))
        {
            return $"Ya existe un estudiante con el número de cuenta '{numeroCuenta}'.";
        }

        if (await estudiantes.ExisteEmailAsync(email, excluirId, cancellationToken))
        {
            return $"Ya existe un estudiante con el correo institucional '{email}'.";
        }

        return null;
    }

    /// <summary>Guarda y traduce las violaciones de restricciones de una petición simultánea.</summary>
    private async Task<Resultado<EstudianteDetalle>?> GuardarAsync(Estudiante estudiante, int? excluirId, CancellationToken cancellationToken)
    {
        // Se capturan antes de guardar: si falla, el contexto se limpia.
        var numeroCuenta = estudiante.NumeroCuenta;
        var email = estudiante.EmailInstitucional;

        var resultado = await unidadDeTrabajo.GuardarCambiosAsync(cancellationToken);
        if (resultado == ResultadoGuardado.Guardado)
        {
            return null;
        }

        if (resultado == ResultadoGuardado.Duplicado)
        {
            // Otra petición simultánea pasó la misma comprobación: se repite para dar el motivo concreto.
            var conflicto = await BuscarDuplicadoAsync(numeroCuenta, email, excluirId, cancellationToken)
                ?? "Ya existe un estudiante con ese número de cuenta o correo institucional.";
            return Resultado<EstudianteDetalle>.Conflicto(conflicto);
        }

        // Una FK solo puede fallar aquí si la ficha se borró a la vez.
        return Resultado<EstudianteDetalle>.NoEncontrado(MensajeNoEncontrado);
    }

    private async Task<Resultado<EstudianteDetalle>> DetalleAsync(int id, bool creado, CancellationToken cancellationToken)
    {
        var detalle = await estudiantes.ObtenerDetalleAsync(id, cancellationToken);
        if (detalle is null)
        {
            return Resultado<EstudianteDetalle>.NoEncontrado(MensajeNoEncontrado);
        }

        return creado ? Resultado<EstudianteDetalle>.Creado(detalle) : Resultado<EstudianteDetalle>.Ok(detalle);
    }

    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "Estudiante creado. EstudianteId={EstudianteId}")]
    private static partial void LogEstudianteCreado(ILogger logger, int estudianteId);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Information, Message = "Estudiante actualizado. EstudianteId={EstudianteId}")]
    private static partial void LogEstudianteActualizado(ILogger logger, int estudianteId);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Information, Message = "Estado de estudiante cambiado (y de su usuario vinculado, si lo tiene). EstudianteId={EstudianteId}, Activo={Activo}, UsuarioId={UsuarioId}")]
    private static partial void LogEstadoEstudiante(ILogger logger, int estudianteId, bool activo, int? usuarioId);

    [LoggerMessage(EventId = 2104, Level = LogLevel.Information, Message = "Estudiante eliminado. EstudianteId={EstudianteId}")]
    private static partial void LogEstudianteEliminado(ILogger logger, int estudianteId);
}
