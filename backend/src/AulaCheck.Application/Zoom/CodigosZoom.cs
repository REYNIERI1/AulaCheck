using System.Globalization;
using System.Text.RegularExpressions;

namespace AulaCheck.Application.Zoom;

/// <summary>Códigos estables de los errores de la Fase 7 (extensión <c>codigo</c> del ProblemDetails) y límites.</summary>
public static partial class CodigosZoom
{
    /// <summary>422: la sesión no admite la operación por su estado.</summary>
    public const string SesionNoActiva = "SESION_NO_ACTIVA";

    /// <summary>422: el lote no corresponde a la reunión de la sesión (proveedor o identificador distintos).</summary>
    public const string ReunionNoCorresponde = "REUNION_NO_CORRESPONDE";

    /// <summary>422: la reunión alcanzaría más eventos guardados de los permitidos.</summary>
    public const string LimiteEventos = "LIMITE_EVENTOS";

    /// <summary>409: la sesión ya tiene reunión (o el identificador externo ya está en uso).</summary>
    public const string ReunionExistente = "REUNION_EXISTENTE";

    /// <summary>409: el participante ya está identificado.</summary>
    public const string ParticipanteYaIdentificado = "PARTICIPANTE_YA_IDENTIFICADO";

    /// <summary>422: el estudiante no existe, está inactivo o no tiene matrícula Activa en la asignatura.</summary>
    public const string EstudianteNoMatriculado = "ESTUDIANTE_NO_MATRICULADO";

    /// <summary>
    /// 409 (D7-1): una clave de idempotencia del lote ya pertenece a otra reunión (índice único global). No es
    /// reintentable.
    /// </summary>
    public const string ConflictoIdempotencia = "CONFLICTO_IDEMPOTENCIA";

    /// <summary>422: el proveedor rechazó el contexto de la reunión.</summary>
    public const string ContextoInvalido = "CONTEXTO_INVALIDO";

    /// <summary>Máximo de eventos por lote.</summary>
    public const int MaxEventosPorLote = 500;

    /// <summary>Máximo de eventos guardados por reunión.</summary>
    public const int MaxEventosPorReunion = 5000;

    /// <summary>Tamaño máximo del cuerpo de la ingesta genérica (256 KB).</summary>
    public const int MaxBytesCuerpo = 256 * 1024;

    /// <summary>Patrón de <c>IdReunionExterna</c> e <c>IdParticipante</c> (con 64 + 64 la clave cabe en 200).</summary>
    public const string PatronIdExterno = "^[A-Za-z0-9._-]{1,64}$";

    /// <summary>Longitud máxima del nombre mostrado.</summary>
    public const int MaxNombreMostrado = 150;

    /// <summary>Longitud máxima del correo.</summary>
    public const int MaxEmail = 256;

    /// <summary>Longitud máxima del proveedor.</summary>
    public const int MaxProveedor = 30;

    /// <summary>Recurso del bloqueo de la ingesta de una sesión.</summary>
    public static string RecursoBloqueo(int sesionId)
        => string.Create(CultureInfo.InvariantCulture, $"AulaCheck:Zoom:Sesion:{sesionId}");

    /// <summary>Indica si el texto es un identificador externo válido (<see cref="PatronIdExterno"/>).</summary>
    public static bool IdExternoValido(string? valor) => valor is not null && IdExterno().IsMatch(valor);

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IdExterno();
}
