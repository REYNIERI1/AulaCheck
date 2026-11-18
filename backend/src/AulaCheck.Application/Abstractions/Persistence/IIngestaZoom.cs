using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Abstractions.Persistence;

/// <summary>Datos de una sesión para la ingesta de eventos (Fase 7). Las fechas tienen <c>Kind = Utc</c>.</summary>
public sealed record SesionParaZoom(
    int Id,
    int AsignaturaId,
    int DocenteId,
    EstadoSesion Estado,
    DateTime? InicioRealUtc,
    DateTime? FinRealUtc);

/// <summary>Reunión virtual de una sesión, con el número de eventos guardados. <c>CreadaEnUtc</c> tiene <c>Kind = Utc</c>.</summary>
public sealed record ReunionResumen(int Id, int SesionId, string Proveedor, string IdReunionExterna, DateTime CreadaEnUtc, int Eventos);

/// <summary>Estudiante activo con matrícula Activa en una asignatura (datos personales: no registrar en logs).</summary>
public sealed record EstudianteMatriculado(int Id, string NumeroCuenta, string NombreCompleto, string EmailInstitucional)
{
    /// <summary>Representación segura para logs: solo el Id.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id);
        return true;
    }
}

/// <summary>Intervalo de participación con los datos del estudiante (lectura). Fechas con <c>Kind = Utc</c>.</summary>
public sealed record ParticipacionLectura(long Id, int EstudianteId, string NumeroCuenta, string NombreCompleto, DateTime EntradaUtc, DateTime? SalidaUtc)
{
    /// <summary>Representación segura para logs: sin número de cuenta ni nombre.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id).Append(", EstudianteId = ").Append(EstudianteId);
        return true;
    }
}

/// <summary>Evento guardado (lectura). Fechas con <c>Kind = Utc</c>. Contiene el correo: no registrar en logs.</summary>
public sealed record EventoLectura(
    long Id,
    string IdParticipanteExterno,
    string NombreMostrado,
    string? Email,
    TipoEventoParticipante Tipo,
    DateTime OcurridoEnUtc,
    DateTime RecibidoEnUtc,
    int? EstudianteId,
    ResultadoEvento Resultado,
    AnomaliaEvento? Anomalia)
{
    /// <summary>Representación segura para logs: sin nombre ni correo.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", IdParticipanteExterno = ").Append(IdParticipanteExterno)
            .Append(", Tipo = ").Append(Tipo)
            .Append(", Resultado = ").Append(Resultado);
        return true;
    }
}

/// <summary>
/// Persistencia de la ingesta de eventos de reunión (Fase 7). Las escrituras se hacen dentro de la transacción de
/// <see cref="IEjecucionSerializada"/> (bloqueo <c>AulaCheck:Zoom:Sesion:{id}</c>) y se guardan con
/// <see cref="IUnidadDeTrabajo"/>. Los métodos "ParaActualizar" devuelven entidades rastreadas.
/// </summary>
public interface IIngestaZoomRepository
{
    /// <summary>Datos de la sesión, o <c>null</c> si no existe.</summary>
    Task<SesionParaZoom?> ObtenerSesionAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Reunión de la sesión, o <c>null</c> si no tiene.</summary>
    Task<ReunionResumen?> ObtenerReunionDeSesionAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Reunión por proveedor e identificador externo, o <c>null</c>.</summary>
    Task<ReunionResumen?> ObtenerReunionPorIdExternoAsync(string proveedor, string idReunionExterna, CancellationToken cancellationToken = default);

    /// <summary>Agrega una reunión nueva.</summary>
    void AgregarReunion(ReunionVirtual reunion);

    /// <summary>Estudiantes <b>activos</b> con matrícula <b>Activa</b> en la asignatura, por número de cuenta e Id.</summary>
    Task<IReadOnlyList<EstudianteMatriculado>> ListarMatriculadosActivosAsync(int asignaturaId, CancellationToken cancellationToken = default);

    /// <summary>Todos los eventos de la reunión, rastreados.</summary>
    Task<List<EventoParticipante>> ListarEventosParaActualizarAsync(int reunionId, CancellationToken cancellationToken = default);

    /// <summary>Agrega un evento nuevo.</summary>
    void AgregarEvento(EventoParticipante evento);

    /// <summary>Vínculos manuales de la reunión: <c>IdParticipanteExterno → EstudianteId</c> (ordinal).</summary>
    Task<IReadOnlyDictionary<string, int>> ObtenerVinculosAsync(int reunionId, CancellationToken cancellationToken = default);

    /// <summary>Agrega un vínculo manual.</summary>
    void AgregarVinculo(VinculoParticipante vinculo);

    /// <summary>Participaciones de la sesión, rastreadas.</summary>
    Task<List<Participacion>> ListarParticipacionesParaActualizarAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Agrega una participación nueva.</summary>
    void AgregarParticipacion(Participacion participacion);

    /// <summary>Marca una participación para borrarla.</summary>
    void EliminarParticipacion(Participacion participacion);

    /// <summary>Participaciones de la sesión con los datos del estudiante (sin rastreo).</summary>
    Task<IReadOnlyList<ParticipacionLectura>> ListarParticipacionesAsync(int sesionId, CancellationToken cancellationToken = default);

    /// <summary>Eventos de la reunión (sin rastreo), por instante e Id.</summary>
    Task<IReadOnlyList<EventoLectura>> ListarEventosAsync(int reunionId, CancellationToken cancellationToken = default);

    /// <summary>Nombre y correo de un usuario (para la identidad del participante en una reunión real).</summary>
    Task<IdentidadUsuario?> ObtenerIdentidadUsuarioAsync(int usuarioId, CancellationToken cancellationToken = default);

    /// <summary>Sesiones En curso de las asignaturas con matrícula Activa del estudiante que tienen reunión del proveedor.</summary>
    Task<IReadOnlyList<SesionEnCursoEstudiante>> ListarSesionesEnCursoDeEstudianteAsync(int estudianteId, string proveedor, CancellationToken cancellationToken = default);
}

/// <summary>Nombre y correo de un usuario (datos personales: no registrar en logs).</summary>
public sealed record IdentidadUsuario(string NombreCompleto, string Email)
{
    /// <summary>Representación segura para logs: sin datos personales.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder) => false;
}

/// <summary>Sesión En curso de un estudiante con reunión virtual (para el botón «Unirme»).</summary>
public sealed record SesionEnCursoEstudiante(int SesionId, int AsignaturaId, string CodigoAsignatura, string NombreAsignatura, string Titulo, DateTime? InicioRealUtc);
