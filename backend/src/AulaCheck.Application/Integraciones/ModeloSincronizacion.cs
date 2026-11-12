using System.Text.Json;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Integraciones;

/// <summary>Contadores de cursos o de estudiantes.</summary>
public sealed record ContadoresEntidad(int Creados, int Vinculados, int SinCambios, int Omitidos)
{
    /// <summary>Todos en cero.</summary>
    public static ContadoresEntidad Cero { get; } = new(0, 0, 0, 0);
}

/// <summary>Contadores de matrículas.</summary>
public sealed record ContadoresMatriculas(int Creadas, int Reactivadas, int Retiradas, int SinCambios, int Omitidas)
{
    /// <summary>Todos en cero.</summary>
    public static ContadoresMatriculas Cero { get; } = new(0, 0, 0, 0, 0);
}

/// <summary>Resumen de una sincronización.</summary>
public sealed record ResumenSincronizacion(ContadoresEntidad Cursos, ContadoresEntidad Estudiantes, ContadoresMatriculas Matriculas)
{
    /// <summary>Resumen sin cambios (p. ej. de una sincronización fallida).</summary>
    public static ResumenSincronizacion Vacio { get; } = new(ContadoresEntidad.Cero, ContadoresEntidad.Cero, ContadoresMatriculas.Cero);
}

/// <summary>
/// Error o advertencia de una sincronización. Nunca incluye correos ni números de cuenta: solo el identificador
/// externo del proveedor y un texto genérico.
/// </summary>
/// <param name="Codigo">Código (ver <see cref="CodigosSincronizacion"/>).</param>
/// <param name="Entidad">Entidad afectada (ver <see cref="EntidadesSincronizacion"/>).</param>
/// <param name="IdExterno">Identificador en el proveedor, si aplica.</param>
/// <param name="Detalle">Texto genérico en español.</param>
public sealed record IncidenciaSincronizacion(string Codigo, string Entidad, string? IdExterno, string Detalle);

/// <summary>Códigos de los errores y las advertencias de la sincronización.</summary>
public static class CodigosSincronizacion
{
    // Elementos individuales (la sincronización continúa).

    /// <summary>El correo del docente del curso no corresponde a ningún docente existente.</summary>
    public const string DocenteNoEncontrado = "DOCENTE_NO_ENCONTRADO";

    /// <summary>El número de cuenta y el correo apuntan a estudiantes distintos (o a uno ya reclamado).</summary>
    public const string ConflictoIdentidad = "CONFLICTO_IDENTIDAD";

    /// <summary>El origen tiene datos distintos de los locales; no se aplican (advertencia).</summary>
    public const string DiferenciaDatos = "DIFERENCIA_DATOS";

    /// <summary>La asignatura o el estudiante están inactivos localmente.</summary>
    public const string EntidadInactiva = "ENTIDAD_INACTIVA";

    /// <summary>Se cancelaron los retiros de un curso por superar el umbral (advertencia).</summary>
    public const string RetiroMasivoBloqueado = "RETIRO_MASIVO_BLOQUEADO";

    /// <summary>La matrícula retirada se creó a mano: no se reactiva (advertencia).</summary>
    public const string MatriculaManualRetirada = "MATRICULA_MANUAL_RETIRADA";

    /// <summary>La entidad local ya está vinculada con otro identificador externo (o el identificador ya se usa).</summary>
    public const string VinculoExistente = "VINCULO_EXISTENTE";

    /// <summary>Un vínculo existente apunta a una entidad local que ya no existe.</summary>
    public const string VinculoInvalido = "VINCULO_INVALIDO";

    // Instantánea (se aborta toda la sincronización).

    /// <summary>Falló la lectura o el formato del proveedor.</summary>
    public const string LecturaFallida = "LECTURA_FALLIDA";

    /// <summary>El proveedor declara la instantánea incompleta.</summary>
    public const string InstantaneaIncompleta = "INSTANTANEA_INCOMPLETA";

    /// <summary>Los totales declarados no coinciden con los recibidos.</summary>
    public const string TotalesNoCoinciden = "TOTALES_NO_COINCIDEN";

    /// <summary>El periodo de la instantánea (o de un curso) no coincide con el solicitado.</summary>
    public const string PeriodoNoCoincide = "PERIODO_NO_COINCIDE";

    /// <summary>La instantánea no tiene cursos.</summary>
    public const string SinCursos = "SIN_CURSOS";

    /// <summary>Identificador externo repetido.</summary>
    public const string IdExternoDuplicado = "ID_EXTERNO_DUPLICADO";

    /// <summary>Clave natural repetida en la instantánea (código+sección+periodo, número de cuenta, correo o curso+estudiante).</summary>
    public const string ClaveDuplicada = "CLAVE_DUPLICADA";

    /// <summary>Una inscripción apunta a un curso o estudiante que no está en la instantánea.</summary>
    public const string ReferenciaInexistente = "REFERENCIA_INEXISTENTE";

    /// <summary>Un dato obligatorio falta, es demasiado largo o no tiene el formato esperado.</summary>
    public const string DatosInvalidos = "DATOS_INVALIDOS";

    /// <summary>La instantánea no corresponde al proveedor o está vacía.</summary>
    public const string InstantaneaInvalida = "INSTANTANEA_INVALIDA";

    // Ejecución.

    /// <summary>Rechazada porque otra sincronización tenía el bloqueo.</summary>
    public const string SincronizacionEnCurso = "SINCRONIZACION_EN_CURSO";

    /// <summary>La ejecución quedó interrumpida (seguía en curso cuando otra obtuvo el bloqueo).</summary>
    public const string Interrumpida = "INTERRUMPIDA";

    /// <summary>Violación de unicidad o de referencia por una edición simultánea.</summary>
    public const string ConflictoConcurrente = "CONFLICTO_CONCURRENTE";

    /// <summary>Error inesperado.</summary>
    public const string ErrorInesperado = "ERROR_INESPERADO";

    /// <summary>La petición se canceló.</summary>
    public const string Cancelada = "CANCELADA";
}

/// <summary>Valores de <see cref="IncidenciaSincronizacion.Entidad"/>.</summary>
public static class EntidadesSincronizacion
{
    /// <summary>Un curso (asignatura local).</summary>
    public const string Curso = "Curso";

    /// <summary>Un estudiante.</summary>
    public const string Estudiante = "Estudiante";

    /// <summary>Una inscripción (matrícula local).</summary>
    public const string Inscripcion = "Inscripcion";

    /// <summary>La instantánea completa.</summary>
    public const string Instantanea = "Instantanea";

    /// <summary>La propia sincronización.</summary>
    public const string Sincronizacion = "Sincronizacion";
}

/// <summary>Sincronización registrada en la bitácora, con su resumen ya interpretado.</summary>
public sealed record SincronizacionDetalle(
    int Id,
    string Proveedor,
    string Tipo,
    string? Periodo,
    DateTime InicioUtc,
    DateTime? FinUtc,
    ResultadoSincronizacion Resultado,
    ResumenSincronizacion Resumen,
    IReadOnlyList<IncidenciaSincronizacion> Errores,
    IReadOnlyList<IncidenciaSincronizacion> Advertencias);

/// <summary>
/// Contenido JSON de <c>integracion.Sincronizaciones.Detalle</c>: <c>{ periodo, resumen, errores, advertencias }</c>.
/// El periodo se guarda aquí porque la tabla no tiene esa columna (sin cambios de esquema).
/// </summary>
public sealed record DetalleSincronizacionJson(
    string? Periodo,
    ResumenSincronizacion Resumen,
    IReadOnlyList<IncidenciaSincronizacion> Errores,
    IReadOnlyList<IncidenciaSincronizacion> Advertencias)
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    /// <summary>Serializa el detalle.</summary>
    public string Serializar() => JsonSerializer.Serialize(this, Opciones);

    /// <summary>
    /// Interpreta el detalle guardado. Si falta o no es válido, devuelve un detalle vacío (nunca lanza).
    /// </summary>
    public static DetalleSincronizacionJson Leer(string? json)
    {
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var leido = JsonSerializer.Deserialize<DetalleSincronizacionJson>(json, Opciones);
                if (leido is not null)
                {
                    return new DetalleSincronizacionJson(
                        leido.Periodo,
                        Completar(leido.Resumen),
                        leido.Errores ?? [],
                        leido.Advertencias ?? []);
                }
            }
            catch (JsonException)
            {
                // Detalle con otro formato: se muestra vacío.
            }
        }

        return new DetalleSincronizacionJson(null, ResumenSincronizacion.Vacio, [], []);
    }

    private static ResumenSincronizacion Completar(ResumenSincronizacion? resumen)
        => resumen is null
            ? ResumenSincronizacion.Vacio
            : new ResumenSincronizacion(
                resumen.Cursos ?? ContadoresEntidad.Cero,
                resumen.Estudiantes ?? ContadoresEntidad.Cero,
                resumen.Matriculas ?? ContadoresMatriculas.Cero);
}
