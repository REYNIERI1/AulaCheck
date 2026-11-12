using System.Globalization;
using System.Text.Json;
using AulaCheck.Application.Abstractions.Integrations;

namespace AulaCheck.Integrations.Canvas;

/// <summary>
/// SIMULADOR de Canvas: implementa <see cref="ICanvasProvider"/> leyendo archivos JSON ficticios con formato "tipo
/// Canvas" (<c>simulators/data/canvas/&lt;periodo&gt;/</c>). No se conecta a Canvas ni a ningún servicio externo.
/// <list type="bullet">
/// <item>Solo lee y traduce al puerto neutral. No aplica reglas de negocio (totales, duplicados, referencias,
/// periodo): eso lo decide el motor de sincronización.</item>
/// <item>Ante cualquier problema de lectura o de formato lanza <see cref="ProveedorExternoException"/> con un mensaje
/// genérico: sin rutas absolutas, sin datos personales y sin la excepción interna (cuyos mensajes de E/S sí llevan rutas).</item>
/// </list>
/// </summary>
public sealed class SimulatedCanvasProvider : ICanvasProvider
{
    /// <summary>Nombre del proveedor simulado.</summary>
    public const string NombreProveedor = "CanvasSimulator";

    /// <summary>Tamaño máximo de cada archivo JSON (protección ante archivos anómalos).</summary>
    public const long TamanoMaximoArchivo = 10 * 1024 * 1024;

    internal const string ArchivoManifest = "manifest.json";
    internal const string ArchivoCursos = "courses.json";
    internal const string ArchivoUsuarios = "users.json";
    internal const string ArchivoInscripciones = "enrollments.json";

    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNameCaseInsensitive = false,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 16,
    };

    private readonly string _rutaDatos;
    private readonly string _contentRootPath;

    /// <summary>Crea el proveedor simulado.</summary>
    /// <param name="opciones">Opciones del simulador (<c>Integrations:Canvas:RutaDatos</c>).</param>
    /// <param name="contentRootPath">Raíz del contenido de la aplicación; base de las rutas relativas.</param>
    public SimulatedCanvasProvider(CanvasSimulatorOptions opciones, string contentRootPath)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(contentRootPath);
        _rutaDatos = opciones.RutaDatos;
        _contentRootPath = contentRootPath;
    }

    /// <inheritdoc />
    public string Proveedor => NombreProveedor;

    /// <inheritdoc />
    public async Task<InstantaneaCanvas> ObtenerInstantaneaAsync(string periodo, CancellationToken ct)
    {
        if (!CanvasDataPathResolver.PeriodoValido(periodo))
        {
            throw new ProveedorExternoException("El periodo solicitado no es válido para el simulador de Canvas (solo letras, dígitos y guiones).");
        }

        // La carpeta se resuelve en cada lectura: si falta, solo falla la sincronización (LECTURA_FALLIDA), no la API.
        var raiz = CanvasDataPathResolver.ResolverRaiz(_rutaDatos, _contentRootPath)
            ?? throw new ProveedorExternoException("No se encontró la carpeta de datos del simulador de Canvas (Integrations:Canvas:RutaDatos).");

        var carpeta = CanvasDataPathResolver.CarpetaPeriodo(raiz, periodo)
            ?? throw new ProveedorExternoException("El periodo solicitado no es válido para el simulador de Canvas.");

        if (!Directory.Exists(carpeta))
        {
            throw new ProveedorExternoException("El simulador de Canvas no tiene datos para el periodo solicitado.");
        }

        var manifest = await LeerAsync<ManifestDto>(carpeta, ArchivoManifest, ct).ConfigureAwait(false);
        var cursos = await LeerAsync<List<CourseDto?>>(carpeta, ArchivoCursos, ct).ConfigureAwait(false);
        var usuarios = await LeerAsync<List<UserDto?>>(carpeta, ArchivoUsuarios, ct).ConfigureAwait(false);
        var inscripciones = await LeerAsync<List<EnrollmentDto?>>(carpeta, ArchivoInscripciones, ct).ConfigureAwait(false);

        return Mapear(manifest, cursos, usuarios, inscripciones);
    }

    private static async Task<T> LeerAsync<T>(string carpeta, string archivo, CancellationToken ct)
        where T : class
    {
        var ruta = Path.Combine(carpeta, archivo);
        try
        {
            var info = new FileInfo(ruta);
            if (!info.Exists)
            {
                throw new ProveedorExternoException($"Falta el archivo '{archivo}' en los datos del simulador de Canvas.");
            }

            if (info.Length > TamanoMaximoArchivo)
            {
                throw new ProveedorExternoException($"El archivo '{archivo}' del simulador de Canvas supera el tamaño máximo permitido.");
            }

            var stream = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                var valor = await JsonSerializer.DeserializeAsync<T>(stream, OpcionesJson, ct).ConfigureAwait(false);
                return valor ?? throw new ProveedorExternoException($"El archivo '{archivo}' del simulador de Canvas está vacío o es null.");
            }
        }
        catch (JsonException ex)
        {
            // Solo el nombre del archivo y la línea; el mensaje de la excepción interna no se propaga.
            var linea = ex.LineNumber is long l ? $" (línea {l + 1})" : string.Empty;
            throw new ProveedorExternoException($"El archivo '{archivo}' del simulador de Canvas no es un JSON válido o no tiene el formato esperado{linea}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            // Los mensajes de E/S incluyen la ruta absoluta: no se propagan.
            throw new ProveedorExternoException($"No se pudo leer el archivo '{archivo}' del simulador de Canvas.");
        }
    }

    private static InstantaneaCanvas Mapear(
        ManifestDto manifest, List<CourseDto?> cursos, List<UserDto?> usuarios, List<EnrollmentDto?> inscripciones)
    {
        if (manifest.Simulado != true || !string.Equals(manifest.Proveedor, NombreProveedor, StringComparison.Ordinal))
        {
            throw new ProveedorExternoException($"El archivo '{ArchivoManifest}' no declara datos simulados de {NombreProveedor}.");
        }

        var periodo = Requerido(manifest.Periodo, ArchivoManifest, null, "periodo");
        var generado = FechaUtc(Requerido(manifest.GeneradoEnUtc, ArchivoManifest, null, "generadoEnUtc"));
        var completo = manifest.Completo
            ?? throw CampoAusente(ArchivoManifest, null, "completo");
        var totales = manifest.Totales ?? throw CampoAusente(ArchivoManifest, null, "totales");
        var totalesDeclarados = new TotalesDeclarados(
            totales.Cursos ?? throw CampoAusente(ArchivoManifest, null, "totales.cursos"),
            totales.Estudiantes ?? throw CampoAusente(ArchivoManifest, null, "totales.estudiantes"),
            totales.Inscripciones ?? throw CampoAusente(ArchivoManifest, null, "totales.inscripciones"));

        var cursosExternos = new List<CursoExterno>(cursos.Count);
        for (var i = 0; i < cursos.Count; i++)
        {
            var c = cursos[i] ?? throw ElementoNulo(ArchivoCursos, i);
            cursosExternos.Add(new CursoExterno(
                Requerido(c.Id, ArchivoCursos, i, "id"),
                Requerido(c.CourseCode, ArchivoCursos, i, "course_code"),
                Requerido(c.Name, ArchivoCursos, i, "name"),
                Requerido(c.Section, ArchivoCursos, i, "section"),
                Requerido(c.Term, ArchivoCursos, i, "term"),
                Requerido(c.TeacherEmail, ArchivoCursos, i, "teacher_email")));
        }

        var estudiantesExternos = new List<EstudianteExterno>(usuarios.Count);
        for (var i = 0; i < usuarios.Count; i++)
        {
            var u = usuarios[i] ?? throw ElementoNulo(ArchivoUsuarios, i);
            var email = string.IsNullOrWhiteSpace(u.Email) ? u.LoginId : u.Email;
            estudiantesExternos.Add(new EstudianteExterno(
                Requerido(u.Id, ArchivoUsuarios, i, "id"),
                Requerido(u.SisUserId, ArchivoUsuarios, i, "sis_user_id"),
                Requerido(u.Name, ArchivoUsuarios, i, "name"),
                Requerido(email, ArchivoUsuarios, i, "email")));
        }

        var inscripcionesExternas = new List<InscripcionExterna>(inscripciones.Count);
        for (var i = 0; i < inscripciones.Count; i++)
        {
            var e = inscripciones[i] ?? throw ElementoNulo(ArchivoInscripciones, i);
            var estado = Requerido(e.EnrollmentState, ArchivoInscripciones, i, "enrollment_state");
            var activa = estado switch
            {
                "active" => true,
                "inactive" or "deleted" => false,
                _ => throw new ProveedorExternoException(
                    $"Valor de 'enrollment_state' desconocido en '{ArchivoInscripciones}' (elemento {i}). Valores admitidos: active, inactive, deleted."),
            };
            inscripcionesExternas.Add(new InscripcionExterna(
                Requerido(e.Id, ArchivoInscripciones, i, "id"),
                Requerido(e.CourseId, ArchivoInscripciones, i, "course_id"),
                Requerido(e.UserId, ArchivoInscripciones, i, "user_id"),
                activa));
        }

        return new InstantaneaCanvas(
            NombreProveedor, periodo, generado, completo, totalesDeclarados,
            cursosExternos, estudiantesExternos, inscripcionesExternas);
    }

    private static string Requerido(string? valor, string archivo, int? elemento, string campo)
        => string.IsNullOrWhiteSpace(valor) ? throw CampoAusente(archivo, elemento, campo) : valor;

    private static ProveedorExternoException CampoAusente(string archivo, int? elemento, string campo)
    {
        var donde = elemento is int i ? $" (elemento {i})" : string.Empty;
        return new ProveedorExternoException($"Falta el campo obligatorio '{campo}' o está vacío en '{archivo}'{donde}.");
    }

    private static ProveedorExternoException ElementoNulo(string archivo, int elemento)
        => new($"El elemento {elemento} de '{archivo}' es null.");

    private static DateTime FechaUtc(string valor)
    {
        // ISO 8601 con Z u offset; si no trae zona, se interpreta como UTC (el campo es "...EnUtc"). Resultado: Kind = Utc.
        if (DateTimeOffset.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var fecha))
        {
            return fecha.UtcDateTime;
        }

        throw new ProveedorExternoException(
            $"El campo 'generadoEnUtc' de '{ArchivoManifest}' no es una fecha válida (formato ISO 8601, por ejemplo 2026-11-10T12:00:00Z).");
    }
}
