namespace AulaCheck.Application.Abstractions.Integrations;

/// <summary>
/// Puerto neutral para leer los datos académicos de Canvas (cursos, estudiantes e inscripciones).
/// Hoy la única implementación es un SIMULADOR (<c>CanvasSimulator</c>), que lee archivos JSON ficticios: no existe
/// ninguna conexión real con Canvas. El motor de sincronización solo conoce estos tipos neutrales.
/// </summary>
public interface ICanvasProvider
{
    /// <summary>Nombre del proveedor (hoy, <c>CanvasSimulator</c>).</summary>
    string Proveedor { get; }

    /// <summary>Obtiene la instantánea completa del periodo.</summary>
    /// <exception cref="ProveedorExternoException">Si falla la lectura o el formato de los datos.</exception>
    Task<InstantaneaCanvas> ObtenerInstantaneaAsync(string periodo, CancellationToken ct);
}

/// <summary>Instantánea de los datos académicos de un periodo, tal como los entrega el proveedor.</summary>
/// <param name="Proveedor">Proveedor que la generó.</param>
/// <param name="Periodo">Periodo académico.</param>
/// <param name="GeneradaEnUtc">Momento de generación (UTC).</param>
/// <param name="Completa">Indica si el proveedor la declara completa.</param>
/// <param name="Totales">Totales que declara el proveedor (se comparan con lo recibido).</param>
/// <param name="Cursos">Cursos.</param>
/// <param name="Estudiantes">Estudiantes.</param>
/// <param name="Inscripciones">Inscripciones de estudiantes en cursos.</param>
public sealed record InstantaneaCanvas(string Proveedor, string Periodo, DateTime GeneradaEnUtc, bool Completa,
    TotalesDeclarados Totales, IReadOnlyList<CursoExterno> Cursos,
    IReadOnlyList<EstudianteExterno> Estudiantes, IReadOnlyList<InscripcionExterna> Inscripciones);

/// <summary>Totales declarados por el proveedor.</summary>
public sealed record TotalesDeclarados(int Cursos, int Estudiantes, int Inscripciones);

/// <summary>Curso del proveedor.</summary>
public sealed record CursoExterno(string IdExterno, string Codigo, string Nombre, string Seccion, string Periodo, string EmailDocente)
{
    /// <summary>Representación segura para logs: el correo del docente no se muestra.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("IdExterno = ").Append(IdExterno)
            .Append(", Codigo = ").Append(Codigo)
            .Append(", Seccion = ").Append(Seccion)
            .Append(", Periodo = ").Append(Periodo);
        return true;
    }
}

/// <summary>Estudiante del proveedor.</summary>
public sealed record EstudianteExterno(string IdExterno, string NumeroCuenta, string NombreCompleto, string EmailInstitucional)
{
    /// <summary>Representación segura para logs: solo el identificador externo.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("IdExterno = ").Append(IdExterno);
        return true;
    }
}

/// <summary>Inscripción de un estudiante en un curso del proveedor.</summary>
public sealed record InscripcionExterna(string IdExterno, string IdCursoExterno, string IdEstudianteExterno, bool Activa);
