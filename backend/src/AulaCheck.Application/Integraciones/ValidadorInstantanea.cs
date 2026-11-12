using AulaCheck.Application.Abstractions.Integrations;

namespace AulaCheck.Application.Integraciones;

/// <summary>
/// Validaciones previas de una instantánea (regla 6 del contrato). Si devuelve algún error, la sincronización se
/// aborta sin tocar los datos académicos. Es pura: no accede a la base ni al proveedor.
/// </summary>
/// <remarks>
/// Los mensajes nunca incluyen correos, números de cuenta ni nombres: solo el identificador externo y el campo.
/// Los identificadores y claves se comparan sin distinguir mayúsculas, igual que la intercalación de la base.
/// </remarks>
public static class ValidadorInstantanea
{
    /// <summary>Número máximo de errores que se informan (el resto se resume).</summary>
    public const int MaximoErrores = 100;

    /// <summary>Longitud máxima de un identificador externo (columna <c>VinculosExternos.IdExterno</c>).</summary>
    public const int IdExternoMaxLength = 100;

    private static readonly StringComparer Comparador = StringComparer.OrdinalIgnoreCase;

    /// <summary>Valida la instantánea frente al periodo solicitado y al proveedor esperado.</summary>
    public static IReadOnlyList<IncidenciaSincronizacion> Validar(InstantaneaCanvas? instantanea, string periodoSolicitado, string proveedorEsperado)
    {
        var errores = new Errores();
        if (instantanea is null || instantanea.Totales is null || instantanea.Cursos is null
            || instantanea.Estudiantes is null || instantanea.Inscripciones is null)
        {
            errores.Instantanea(CodigosSincronizacion.InstantaneaInvalida, "El proveedor devolvió una instantánea vacía o incompleta en su estructura.");
            return errores.Lista;
        }

        if (!string.Equals(instantanea.Proveedor?.Trim(), proveedorEsperado, StringComparison.Ordinal))
        {
            errores.Instantanea(CodigosSincronizacion.InstantaneaInvalida, "La instantánea no corresponde al proveedor configurado.");
        }

        if (!instantanea.Completa)
        {
            errores.Instantanea(CodigosSincronizacion.InstantaneaIncompleta, "El proveedor declara que la instantánea está incompleta.");
        }

        if (!Comparador.Equals(instantanea.Periodo?.Trim() ?? string.Empty, periodoSolicitado))
        {
            errores.Instantanea(CodigosSincronizacion.PeriodoNoCoincide, "El periodo de la instantánea no coincide con el solicitado.");
        }

        var totales = instantanea.Totales;
        if (totales.Cursos != instantanea.Cursos.Count
            || totales.Estudiantes != instantanea.Estudiantes.Count
            || totales.Inscripciones != instantanea.Inscripciones.Count)
        {
            errores.Instantanea(CodigosSincronizacion.TotalesNoCoinciden, "Los totales declarados no coinciden con los datos recibidos.");
        }

        if (instantanea.Cursos.Count == 0)
        {
            errores.Instantanea(CodigosSincronizacion.SinCursos, "La instantánea no contiene cursos.");
        }

        ValidarCursos(instantanea.Cursos, periodoSolicitado, errores);
        ValidarEstudiantes(instantanea.Estudiantes, errores);
        ValidarInscripciones(instantanea, errores);

        return errores.Lista;
    }

    private static void ValidarCursos(IReadOnlyList<CursoExterno> cursos, string periodoSolicitado, Errores errores)
    {
        var ids = new HashSet<string>(Comparador);
        var claves = new HashSet<string>(Comparador);
        for (var i = 0; i < cursos.Count; i++)
        {
            var curso = cursos[i];
            if (curso is null || !IdValido(curso.IdExterno))
            {
                errores.Agregar(CodigosSincronizacion.DatosInvalidos, EntidadesSincronizacion.Curso, null, $"El curso en la posición {i + 1} no tiene un identificador externo válido.");
                continue;
            }

            var id = curso.IdExterno.Trim();
            if (!ids.Add(id))
            {
                errores.Agregar(CodigosSincronizacion.IdExternoDuplicado, EntidadesSincronizacion.Curso, id, "El identificador externo del curso está repetido.");
            }

            var invalidos = new List<string>();
            Texto(curso.Codigo, 20, "código", invalidos);
            Texto(curso.Nombre, 150, "nombre", invalidos);
            Texto(curso.Seccion, 10, "sección", invalidos);
            Texto(curso.Periodo, 20, "periodo", invalidos);
            Email(curso.EmailDocente, "correo del docente", invalidos);
            if (invalidos.Count > 0)
            {
                errores.Agregar(CodigosSincronizacion.DatosInvalidos, EntidadesSincronizacion.Curso, id, $"Datos no válidos: {string.Join(", ", invalidos)}.");
                continue;
            }

            if (!Comparador.Equals(curso.Periodo.Trim(), periodoSolicitado))
            {
                errores.Agregar(CodigosSincronizacion.PeriodoNoCoincide, EntidadesSincronizacion.Curso, id, "El periodo del curso no coincide con el solicitado.");
            }

            if (!claves.Add(ClaveCurso(curso.Codigo, curso.Seccion, curso.Periodo)))
            {
                errores.Agregar(CodigosSincronizacion.ClaveDuplicada, EntidadesSincronizacion.Curso, id, "Otro curso de la instantánea tiene el mismo código, sección y periodo.");
            }
        }
    }

    private static void ValidarEstudiantes(IReadOnlyList<EstudianteExterno> estudiantes, Errores errores)
    {
        var ids = new HashSet<string>(Comparador);
        var cuentas = new HashSet<string>(Comparador);
        var correos = new HashSet<string>(Comparador);
        for (var i = 0; i < estudiantes.Count; i++)
        {
            var estudiante = estudiantes[i];
            if (estudiante is null || !IdValido(estudiante.IdExterno))
            {
                errores.Agregar(CodigosSincronizacion.DatosInvalidos, EntidadesSincronizacion.Estudiante, null, $"El estudiante en la posición {i + 1} no tiene un identificador externo válido.");
                continue;
            }

            var id = estudiante.IdExterno.Trim();
            if (!ids.Add(id))
            {
                errores.Agregar(CodigosSincronizacion.IdExternoDuplicado, EntidadesSincronizacion.Estudiante, id, "El identificador externo del estudiante está repetido.");
            }

            var invalidos = new List<string>();
            Texto(estudiante.NumeroCuenta, 20, "número de cuenta", invalidos);
            Texto(estudiante.NombreCompleto, 150, "nombre", invalidos);
            Email(estudiante.EmailInstitucional, "correo institucional", invalidos);
            if (invalidos.Count > 0)
            {
                errores.Agregar(CodigosSincronizacion.DatosInvalidos, EntidadesSincronizacion.Estudiante, id, $"Datos no válidos: {string.Join(", ", invalidos)}.");
                continue;
            }

            if (!cuentas.Add(estudiante.NumeroCuenta.Trim()) || !correos.Add(NormalizarEmail(estudiante.EmailInstitucional)))
            {
                errores.Agregar(CodigosSincronizacion.ClaveDuplicada, EntidadesSincronizacion.Estudiante, id, "Otro estudiante de la instantánea tiene el mismo número de cuenta o correo institucional.");
            }
        }
    }

    private static void ValidarInscripciones(InstantaneaCanvas instantanea, Errores errores)
    {
        var cursos = new HashSet<string>(instantanea.Cursos.Where(c => c is not null && IdValido(c.IdExterno)).Select(c => c.IdExterno.Trim()), Comparador);
        var estudiantes = new HashSet<string>(instantanea.Estudiantes.Where(e => e is not null && IdValido(e.IdExterno)).Select(e => e.IdExterno.Trim()), Comparador);
        var ids = new HashSet<string>(Comparador);
        var pares = new HashSet<string>(Comparador);
        var inscripciones = instantanea.Inscripciones;
        for (var i = 0; i < inscripciones.Count; i++)
        {
            var inscripcion = inscripciones[i];
            if (inscripcion is null || !IdValido(inscripcion.IdExterno))
            {
                errores.Agregar(CodigosSincronizacion.DatosInvalidos, EntidadesSincronizacion.Inscripcion, null, $"La inscripción en la posición {i + 1} no tiene un identificador externo válido.");
                continue;
            }

            var id = inscripcion.IdExterno.Trim();
            if (!ids.Add(id))
            {
                errores.Agregar(CodigosSincronizacion.IdExternoDuplicado, EntidadesSincronizacion.Inscripcion, id, "El identificador externo de la inscripción está repetido.");
            }

            var curso = inscripcion.IdCursoExterno?.Trim();
            var estudiante = inscripcion.IdEstudianteExterno?.Trim();
            if (string.IsNullOrEmpty(curso) || !cursos.Contains(curso))
            {
                errores.Agregar(CodigosSincronizacion.ReferenciaInexistente, EntidadesSincronizacion.Inscripcion, id, "La inscripción apunta a un curso que no está en la instantánea.");
                continue;
            }

            if (string.IsNullOrEmpty(estudiante) || !estudiantes.Contains(estudiante))
            {
                errores.Agregar(CodigosSincronizacion.ReferenciaInexistente, EntidadesSincronizacion.Inscripcion, id, "La inscripción apunta a un estudiante que no está en la instantánea.");
                continue;
            }

            if (!pares.Add(curso + "\u001F" + estudiante))
            {
                errores.Agregar(CodigosSincronizacion.ClaveDuplicada, EntidadesSincronizacion.Inscripcion, id, "Otra inscripción une al mismo estudiante con el mismo curso.");
            }
        }
    }

    /// <summary>Clave natural de un curso (código, sección y periodo recortados).</summary>
    internal static string ClaveCurso(string codigo, string seccion, string periodo)
        => codigo.Trim() + "\u001F" + seccion.Trim() + "\u001F" + periodo.Trim();

    /// <summary>Correo recortado y en minúsculas (igual que el dominio).</summary>
    internal static string NormalizarEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool IdValido(string? id)
        => !string.IsNullOrWhiteSpace(id) && id.Trim().Length <= IdExternoMaxLength;

    private static void Texto(string? valor, int maximo, string campo, List<string> invalidos)
    {
        if (string.IsNullOrWhiteSpace(valor) || valor.Trim().Length > maximo)
        {
            invalidos.Add(campo);
        }
    }

    private static void Email(string? valor, string campo, List<string> invalidos)
    {
        var email = valor?.Trim();
        var arroba = email?.IndexOf('@', StringComparison.Ordinal) ?? -1;
        if (string.IsNullOrEmpty(email) || email.Length > 256 || arroba <= 0 || arroba == email.Length - 1)
        {
            invalidos.Add(campo);
        }
    }

    /// <summary>Acumulador con tope de errores.</summary>
    private sealed class Errores
    {
        private int omitidos;

        public List<IncidenciaSincronizacion> Lista { get; } = [];

        public void Instantanea(string codigo, string detalle)
            => Agregar(codigo, EntidadesSincronizacion.Instantanea, null, detalle);

        public void Agregar(string codigo, string entidad, string? idExterno, string detalle)
        {
            if (Lista.Count < MaximoErrores)
            {
                Lista.Add(new IncidenciaSincronizacion(codigo, entidad, idExterno, detalle));
                return;
            }

            omitidos++;
            var resumen = new IncidenciaSincronizacion(
                CodigosSincronizacion.DatosInvalidos,
                EntidadesSincronizacion.Instantanea,
                null,
                $"Hay {omitidos} errores más que no se muestran.");
            if (Lista.Count == MaximoErrores)
            {
                Lista.Add(resumen);
            }
            else
            {
                Lista[^1] = resumen;
            }
        }
    }
}
