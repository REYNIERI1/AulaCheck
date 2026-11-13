using System.Text;
using AulaCheck.Application.Abstractions.Integrations;

namespace AulaCheck.Application.Zoom;

/// <summary>Anomalía informada en el resultado de una ingesta (<c>{ codigo, idParticipante, ocurridoEnUtc }</c>).</summary>
public sealed record AnomaliaIngesta(string Codigo, string IdParticipante, DateTime OcurridoEnUtc);

/// <summary>Cambios en <c>academico.Participaciones</c> de los estudiantes afectados.</summary>
public sealed record ResumenParticipaciones(int Creadas, int Actualizadas, int Eliminadas, int SinCambios)
{
    /// <summary>Sin cambios ni filas consideradas.</summary>
    public static ResumenParticipaciones Vacio { get; } = new(0, 0, 0, 0);
}

/// <summary>
/// Resultado de una ingesta, vinculación o reproceso (<c>IngestaResultadoDto</c>). No contiene datos personales.
/// </summary>
/// <param name="SesionId">Sesión.</param>
/// <param name="ReunionId">Reunión.</param>
/// <param name="Recibidos">Eventos del lote (0 en vinculación y reproceso).</param>
/// <param name="Nuevos">Eventos guardados (aceptados + rechazados).</param>
/// <param name="Duplicados">Eventos con una clave ya guardada o repetida dentro del lote (no se guardan).</param>
/// <param name="Aceptados">Nuevos aceptados.</param>
/// <param name="Rechazados">Nuevos rechazados.</param>
/// <param name="Anomalias">Anomalías de los eventos de la operación, en orden cronológico.</param>
/// <param name="Participaciones">Cambios en las participaciones.</param>
/// <param name="NoIdentificados">Participantes de la reunión que siguen sin identificar.</param>
/// <param name="ParticipantesOmitidos">Participantes de un escenario omitidos por falta de matriculados (0 si no aplica).</param>
public sealed record ResultadoIngesta(
    int SesionId,
    int ReunionId,
    int Recibidos,
    int Nuevos,
    int Duplicados,
    int Aceptados,
    int Rechazados,
    IReadOnlyList<AnomaliaIngesta> Anomalias,
    ResumenParticipaciones Participaciones,
    int NoIdentificados,
    int ParticipantesOmitidos);

/// <summary>Intervalo de una participación (lectura).</summary>
public sealed record IntervaloLectura(long Id, DateTime EntradaUtc, DateTime? SalidaUtc);

/// <summary>
/// Participación de un estudiante en una sesión (<c>ParticipacionEstudianteDto</c>). Los minutos son la suma bruta de
/// los intervalos (un intervalo abierto cuenta hasta la hora del servidor); el cálculo real es de la Fase 8.
/// </summary>
public sealed record ParticipacionEstudiante(
    int EstudianteId,
    string NumeroCuenta,
    string NombreCompleto,
    IReadOnlyList<IntervaloLectura> Intervalos,
    int Reconexiones,
    decimal MinutosConectadoBruto)
{
    /// <summary>Representación segura para logs: sin número de cuenta ni nombre.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("EstudianteId = ").Append(EstudianteId)
            .Append(", Intervalos = ").Append(Intervalos?.Count ?? 0)
            .Append(", Reconexiones = ").Append(Reconexiones);
        return true;
    }
}

/// <summary>Participante sin identificar (<c>ParticipanteNoIdentificadoDto</c>). El correo solo se publica aquí.</summary>
public sealed record ParticipanteNoIdentificado(string IdParticipanteExterno, string NombreMostrado, string? Email, int Eventos, DateTime PrimerEventoUtc)
{
    /// <summary>Representación segura para logs: nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("IdParticipanteExterno = ").Append(IdParticipanteExterno)
            .Append(", NombreMostrado = ").Append(DatosPersonalesSeguros.Texto(NombreMostrado))
            .Append(", Email = ").Append(Email is null ? "null" : DatosPersonalesSeguros.Email(Email))
            .Append(", Eventos = ").Append(Eventos);
        return true;
    }
}

/// <summary>Parámetros del generador aleatorio pedidos por el cliente.</summary>
public sealed record SolicitudAleatoria(int Semilla, int Participantes, int PorcentajeNoIdentificados, int ReconexionesMaximas, ModoTiempo Modo);
