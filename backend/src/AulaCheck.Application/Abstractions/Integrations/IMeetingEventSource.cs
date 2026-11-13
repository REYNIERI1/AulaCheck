using System.Text;
using AulaCheck.Application.Auth;

namespace AulaCheck.Application.Abstractions.Integrations;

/// <summary>
/// Puerto neutral para obtener los eventos de ingreso y salida de los participantes de una reunión virtual.
/// Hoy la única implementación es un SIMULADOR (<c>ZoomSimulator</c>), con escenarios JSON ficticios: no existe
/// ninguna conexión real con Zoom. El motor de ingesta solo conoce estos tipos neutrales; el formato tipo Zoom
/// (<c>participant_joined</c>/<c>participant_left</c>) es asunto exclusivo del simulador.
/// </summary>
public interface IMeetingEventSource
{
    /// <summary>Nombre del proveedor (hoy, <c>ZoomSimulator</c>).</summary>
    string Proveedor { get; }

    /// <summary>Lista los escenarios disponibles.</summary>
    /// <exception cref="ProveedorReunionException">Si falla la lectura o el formato de los escenarios.</exception>
    IReadOnlyList<EscenarioReunion> ListarEscenarios();

    /// <summary>Genera los eventos de un escenario para la reunión indicada.</summary>
    /// <exception cref="ProveedorReunionException">Si el escenario no existe o falla su lectura o formato.</exception>
    LoteEventosReunion ObtenerEscenario(string nombre, ContextoReunion contexto);

    /// <summary>Genera eventos aleatorios reproducibles (misma semilla y contexto → mismos eventos).</summary>
    /// <exception cref="ProveedorReunionException">Si los parámetros están fuera de los límites.</exception>
    LoteEventosReunion GenerarAleatorio(ParametrosGeneracion parametros, ContextoReunion contexto);
}

/// <summary>Contexto de la reunión con el que el proveedor genera los eventos.</summary>
/// <param name="IdReunionExterna">Identificador de la reunión en el proveedor.</param>
/// <param name="InicioRealUtc">Inicio real de la sesión (UTC).</param>
/// <param name="FinEfectivoUtc"><c>FinReal ?? ahora</c> (UTC).</param>
/// <param name="Modo">Cómo se convierten los desfases del escenario en instantes.</param>
/// <param name="Matriculados">Estudiantes con matrícula activa, ordenados por número de cuenta (sustituyen los
/// marcadores <c>{matriculado:n}</c>).</param>
public sealed record ContextoReunion(string IdReunionExterna, DateTime InicioRealUtc, DateTime FinEfectivoUtc,
    ModoTiempo Modo, IReadOnlyList<ParticipanteConocido> Matriculados)
{
    /// <summary>Representación segura para logs: sin los datos de los matriculados, solo cuántos son.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("IdReunionExterna = ").Append(IdReunionExterna)
            .Append(", InicioRealUtc = ").Append(InicioRealUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture))
            .Append(", FinEfectivoUtc = ").Append(FinEfectivoUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture))
            .Append(", Modo = ").Append(Modo)
            .Append(", Matriculados = ").Append(Matriculados?.Count ?? 0);
        return true;
    }
}

/// <summary>Conversión de los desfases del escenario a instantes.</summary>
public enum ModoTiempo
{
    /// <summary>Por defecto: <c>t = InicioReal + desfase / DuracionNominal × (FinEfectivo − InicioReal)</c>.</summary>
    Escalado,

    /// <summary><c>t = InicioReal + desfase</c>.</summary>
    Real,
}

/// <summary>Estudiante conocido que el proveedor usa para sustituir los marcadores de un escenario.</summary>
/// <param name="NombreCompleto">Nombre completo.</param>
/// <param name="EmailInstitucional">Correo institucional.</param>
public sealed record ParticipanteConocido(string NombreCompleto, string EmailInstitucional)
{
    /// <summary>Representación segura para logs: nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("NombreCompleto = ").Append(DatosPersonalesSeguros.Texto(NombreCompleto))
            .Append(", EmailInstitucional = ").Append(DatosPersonalesSeguros.Email(EmailInstitucional));
        return true;
    }
}

/// <summary>Escenario disponible en el proveedor.</summary>
/// <param name="Nombre">Nombre (p. ej. <c>asistencia-normal</c>).</param>
/// <param name="Descripcion">Descripción.</param>
/// <param name="DuracionNominalMinutos">Duración nominal sobre la que se expresan los desfases.</param>
/// <param name="Participantes">Número de participantes.</param>
/// <param name="Eventos">Número de eventos.</param>
public sealed record EscenarioReunion(string Nombre, string Descripcion, int DuracionNominalMinutos, int Participantes, int Eventos);

/// <summary>Lote de eventos de una reunión, tal como lo entrega el proveedor.</summary>
/// <param name="Proveedor">Proveedor que lo generó.</param>
/// <param name="IdReunionExterna">Reunión a la que pertenecen los eventos.</param>
/// <param name="Eventos">Eventos (en el orden en que llegan; puede no ser cronológico).</param>
/// <param name="ParticipantesOmitidos">Participantes de un escenario que se omitieron porque la asignatura no tiene
/// suficientes matriculados activos para sus marcadores (0 si no aplica).</param>
public sealed record LoteEventosReunion(string Proveedor, string IdReunionExterna, IReadOnlyList<EventoReunionExterno> Eventos,
    int ParticipantesOmitidos = 0)
{
    /// <summary>Representación segura para logs: solo cuántos eventos trae.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Proveedor = ").Append(Proveedor)
            .Append(", IdReunionExterna = ").Append(IdReunionExterna)
            .Append(", Eventos = ").Append(Eventos?.Count ?? 0)
            .Append(", ParticipantesOmitidos = ").Append(ParticipantesOmitidos);
        return true;
    }
}

/// <summary>Evento normalizado de un participante.</summary>
/// <param name="Tipo">Ingreso o salida.</param>
/// <param name="IdParticipante">Identificador del participante dentro de la reunión.</param>
/// <param name="NombreMostrado">Nombre que mostró el participante.</param>
/// <param name="Email">Correo informado, o <c>null</c>.</param>
/// <param name="OcurridoEnUtc">Momento del evento (UTC).</param>
public sealed record EventoReunionExterno(TipoEventoReunion Tipo, string IdParticipante, string NombreMostrado,
    string? Email, DateTime OcurridoEnUtc)
{
    /// <summary>Representación segura para logs: nombre y correo enmascarados.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Tipo = ").Append(Tipo)
            .Append(", IdParticipante = ").Append(IdParticipante)
            .Append(", NombreMostrado = ").Append(DatosPersonalesSeguros.Texto(NombreMostrado))
            .Append(", Email = ").Append(Email is null ? "null" : DatosPersonalesSeguros.Email(Email))
            .Append(", OcurridoEnUtc = ").Append(OcurridoEnUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}

/// <summary>Tipo de evento normalizado. Se almacena como <c>Ingreso</c> / <c>Salida</c>.</summary>
public enum TipoEventoReunion
{
    /// <summary>El participante entró (se guarda como <c>Ingreso</c>).</summary>
    ParticipantJoined,

    /// <summary>El participante salió (se guarda como <c>Salida</c>).</summary>
    ParticipantLeft,
}

/// <summary>Parámetros del generador aleatorio reproducible.</summary>
/// <param name="Semilla">Semilla de <see cref="System.Random"/>.</param>
/// <param name="Participantes">1 a 60.</param>
/// <param name="PorcentajeNoIdentificados">0 a 50.</param>
/// <param name="ReconexionesMaximas">0 a 5.</param>
public sealed record ParametrosGeneracion(int Semilla, int Participantes, int PorcentajeNoIdentificados, int ReconexionesMaximas);

/// <summary>Enmascarado de datos personales para el <c>ToString()</c> de los records del puerto.</summary>
internal static class DatosPersonalesSeguros
{
    /// <summary>Correo: <c>do***@dominio</c> (mismo criterio que <see cref="AuthService.EnmascararEmail"/>).</summary>
    public static string Email(string? email) => AuthService.EnmascararEmail(email);

    /// <summary>Texto: las 2 primeras letras + <c>***</c>; si es más corto, solo <c>***</c>.</summary>
    public static string Texto(string? texto)
    {
        var recortado = texto?.Trim() ?? string.Empty;
        return recortado.Length <= 2 ? "***" : recortado[..2] + "***";
    }
}
