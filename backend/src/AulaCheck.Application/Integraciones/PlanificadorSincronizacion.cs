using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Integraciones;

/// <summary>Referencia a una entidad local: existente (por Id) o creada en este plan (por su identificador externo).</summary>
public sealed record ReferenciaEntidad(int? Id, string? IdExternoNuevo)
{
    /// <summary>Entidad existente.</summary>
    public static ReferenciaEntidad Existente(int id) => new(id, null);

    /// <summary>Entidad que crea el plan.</summary>
    public static ReferenciaEntidad Nueva(string idExterno) => new(null, idExterno);
}

/// <summary>Asignatura que se crea (activa), con su vínculo.</summary>
public sealed record AsignaturaNueva(string IdExterno, string Codigo, string Nombre, string Seccion, string Periodo, int DocenteId);

/// <summary>Estudiante que se crea (activo y sin usuario), con su vínculo.</summary>
public sealed record EstudianteNuevo(string IdExterno, string NumeroCuenta, string NombreCompleto, string EmailInstitucional)
{
    /// <summary>Representación segura para logs: solo el identificador externo.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("IdExterno = ").Append(IdExterno);
        return true;
    }
}

/// <summary>Vínculo nuevo de una entidad local existente.</summary>
public sealed record VinculoNuevo(TipoEntidadExterna Tipo, int EntidadId, string IdExterno);

/// <summary>Matrícula que se crea (activa) y que queda administrada por un vínculo <c>Matricula</c>.</summary>
public sealed record MatriculaNueva(string IdExternoInscripcion, ReferenciaEntidad Asignatura, ReferenciaEntidad Estudiante);

/// <summary>Operaciones que produce el planificador, junto con el resumen y las incidencias.</summary>
public sealed record PlanSincronizacion(
    IReadOnlyList<AsignaturaNueva> AsignaturasNuevas,
    IReadOnlyList<EstudianteNuevo> EstudiantesNuevos,
    IReadOnlyList<VinculoNuevo> VinculosNuevos,
    IReadOnlyList<MatriculaNueva> MatriculasNuevas,
    IReadOnlyList<int> MatriculasAReactivar,
    IReadOnlyList<int> MatriculasARetirar,
    ResumenSincronizacion Resumen,
    IReadOnlyList<IncidenciaSincronizacion> Errores,
    IReadOnlyList<IncidenciaSincronizacion> Advertencias)
{
    /// <summary>Indica si el plan modifica algo.</summary>
    public bool TieneCambios => AsignaturasNuevas.Count > 0 || EstudiantesNuevos.Count > 0 || VinculosNuevos.Count > 0
        || MatriculasNuevas.Count > 0 || MatriculasAReactivar.Count > 0 || MatriculasARetirar.Count > 0;
}

/// <summary>
/// Planificador puro de la sincronización con Canvas (reglas 2 a 6 del contrato): recibe una instantánea ya validada
/// (<see cref="ValidadorInstantanea"/>) y el estado local, y produce las operaciones. No accede a la base: se prueba
/// con datos en memoria.
/// </summary>
/// <remarks>
/// Los identificadores, códigos, números de cuenta y correos se comparan sin distinguir mayúsculas (como la
/// intercalación <c>Modern_Spanish_CI_AS</c> de la base). Nunca se sobrescriben datos locales: las diferencias se
/// informan como advertencias <c>DIFERENCIA_DATOS</c>, sin valores.
/// </remarks>
public static class PlanificadorSincronizacion
{
    private static readonly StringComparer Comparador = StringComparer.OrdinalIgnoreCase;

    /// <summary>Calcula el plan.</summary>
    public static PlanSincronizacion Planificar(InstantaneaCanvas instantanea, EstadoLocalCanvas local, UmbralRetiro umbral)
    {
        ArgumentNullException.ThrowIfNull(instantanea);
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(umbral);
        return new Planificacion(instantanea, local, umbral).Ejecutar();
    }

    /// <summary>Consulta de estado local que necesita la instantánea.</summary>
    public static ConsultaEstadoLocalCanvas ConsultaPara(InstantaneaCanvas instantanea, string proveedor, string periodo)
    {
        ArgumentNullException.ThrowIfNull(instantanea);
        return new ConsultaEstadoLocalCanvas(
            proveedor,
            periodo,
            Distintos(instantanea.Cursos.Select(c => c.IdExterno.Trim())),
            Distintos(instantanea.Cursos.Select(c => c.Codigo.Trim())),
            Distintos(instantanea.Cursos.Select(c => ValidadorInstantanea.NormalizarEmail(c.EmailDocente))),
            Distintos(instantanea.Estudiantes.Select(e => e.IdExterno.Trim())),
            Distintos(instantanea.Estudiantes.Select(e => e.NumeroCuenta.Trim())),
            Distintos(instantanea.Estudiantes.Select(e => ValidadorInstantanea.NormalizarEmail(e.EmailInstitucional))),
            Distintos(instantanea.Inscripciones.Select(i => i.IdExterno.Trim())));
    }

    private static List<string> Distintos(IEnumerable<string> valores) => valores.Distinct(Comparador).ToList();

    /// <summary>Estado de una ejecución del planificador.</summary>
    private sealed class Planificacion(InstantaneaCanvas instantanea, EstadoLocalCanvas local, UmbralRetiro umbral)
    {
        // Índices del estado local.
        private readonly Dictionary<string, int> vinculoAsignatura = new(Comparador);
        private readonly Dictionary<int, string> asignaturaVinculada = [];
        private readonly Dictionary<string, int> vinculoEstudiante = new(Comparador);
        private readonly Dictionary<int, string> estudianteVinculado = [];
        private readonly Dictionary<string, int> vinculoMatricula = new(Comparador);
        private readonly Dictionary<int, AsignaturaLocal> asignaturasPorId = [];
        private readonly Dictionary<string, AsignaturaLocal> asignaturasPorClave = new(Comparador);
        private readonly Dictionary<string, DocenteLocal> docentesPorEmail = new(Comparador);
        private readonly Dictionary<int, EstudianteLocal> estudiantesPorId = [];
        private readonly Dictionary<string, EstudianteLocal> estudiantesPorCuenta = new(Comparador);
        private readonly Dictionary<string, EstudianteLocal> estudiantesPorEmail = new(Comparador);
        private readonly Dictionary<int, Dictionary<int, MatriculaLocal>> matriculasPorAsignatura = [];

        // Resolución.
        private readonly Dictionary<string, Resuelta> cursos = new(Comparador);
        private readonly Dictionary<string, Resuelta> estudiantes = new(Comparador);
        private readonly HashSet<int> asignaturasReclamadas = [];
        private readonly HashSet<int> estudiantesReclamados = [];

        // Estudiantes locales que podrían corresponder a un estudiante omitido: nunca se retiran por "ausentes".
        private readonly HashSet<int> estudiantesProtegidos = [];

        // Operaciones e incidencias.
        private readonly List<AsignaturaNueva> asignaturasNuevas = [];
        private readonly List<EstudianteNuevo> estudiantesNuevos = [];
        private readonly List<VinculoNuevo> vinculosNuevos = [];
        private readonly List<MatriculaNueva> matriculasNuevas = [];
        private readonly List<int> reactivar = [];
        private readonly List<int> retirar = [];
        private readonly List<IncidenciaSincronizacion> errores = [];
        private readonly List<IncidenciaSincronizacion> advertencias = [];

        private int cursosCreados, cursosVinculados, cursosSinCambios, cursosOmitidos;
        private int estCreados, estVinculados, estSinCambios, estOmitidos;
        private int matCreadas, matReactivadas, matRetiradas, matSinCambios, matOmitidas;

        public PlanSincronizacion Ejecutar()
        {
            Indexar();
            foreach (var curso in instantanea.Cursos)
            {
                ResolverCurso(curso);
            }

            foreach (var estudiante in instantanea.Estudiantes)
            {
                ResolverEstudiante(estudiante);
            }

            var inscripcionesPorCurso = instantanea.Inscripciones
                .GroupBy(i => i.IdCursoExterno.Trim(), Comparador)
                .ToDictionary(g => g.Key, g => g.ToList(), Comparador);
            foreach (var curso in instantanea.Cursos)
            {
                var id = curso.IdExterno.Trim();
                PlanificarMatriculas(id, inscripcionesPorCurso.TryGetValue(id, out var lista) ? lista : []);
            }

            return new PlanSincronizacion(
                asignaturasNuevas,
                estudiantesNuevos,
                vinculosNuevos,
                matriculasNuevas,
                reactivar,
                retirar,
                new ResumenSincronizacion(
                    new ContadoresEntidad(cursosCreados, cursosVinculados, cursosSinCambios, cursosOmitidos),
                    new ContadoresEntidad(estCreados, estVinculados, estSinCambios, estOmitidos),
                    new ContadoresMatriculas(matCreadas, matReactivadas, matRetiradas, matSinCambios, matOmitidas)),
                errores,
                advertencias);
        }

        private void Indexar()
        {
            foreach (var v in local.Vinculos)
            {
                switch (v.Tipo)
                {
                    case TipoEntidadExterna.Asignatura:
                        vinculoAsignatura.TryAdd(v.IdExterno, v.EntidadId);
                        asignaturaVinculada.TryAdd(v.EntidadId, v.IdExterno);
                        break;
                    case TipoEntidadExterna.Estudiante:
                        vinculoEstudiante.TryAdd(v.IdExterno, v.EntidadId);
                        estudianteVinculado.TryAdd(v.EntidadId, v.IdExterno);
                        break;
                    case TipoEntidadExterna.Matricula:
                        vinculoMatricula.TryAdd(v.IdExterno, v.EntidadId);
                        break;
                }
            }

            foreach (var a in local.Asignaturas)
            {
                asignaturasPorId.TryAdd(a.Id, a);
                asignaturasPorClave.TryAdd(ValidadorInstantanea.ClaveCurso(a.Codigo, a.Seccion, a.Periodo), a);
            }

            foreach (var d in local.Docentes)
            {
                docentesPorEmail.TryAdd(ValidadorInstantanea.NormalizarEmail(d.Email), d);
            }

            foreach (var e in local.Estudiantes)
            {
                estudiantesPorId.TryAdd(e.Id, e);
                estudiantesPorCuenta.TryAdd(e.NumeroCuenta.Trim(), e);
                estudiantesPorEmail.TryAdd(ValidadorInstantanea.NormalizarEmail(e.EmailInstitucional), e);
            }

            foreach (var m in local.Matriculas)
            {
                if (!matriculasPorAsignatura.TryGetValue(m.AsignaturaId, out var porEstudiante))
                {
                    porEstudiante = [];
                    matriculasPorAsignatura[m.AsignaturaId] = porEstudiante;
                }

                porEstudiante.TryAdd(m.EstudianteId, m);
            }
        }

        // Regla 2: cursos → asignaturas.
        private void ResolverCurso(CursoExterno curso)
        {
            var id = curso.IdExterno.Trim();
            if (vinculoAsignatura.TryGetValue(id, out var asignaturaId))
            {
                if (!asignaturasPorId.TryGetValue(asignaturaId, out var vinculada) || !asignaturasReclamadas.Add(asignaturaId))
                {
                    cursosOmitidos++;
                    Error(CodigosSincronizacion.VinculoInvalido, EntidadesSincronizacion.Curso, id, "El vínculo del curso apunta a una asignatura que ya no existe.");
                    return;
                }

                cursosSinCambios++;
                DiferenciasCurso(curso, vinculada, porVinculo: true);
                cursos[id] = new Resuelta(ReferenciaEntidad.Existente(vinculada.Id), vinculada.Activa);
                return;
            }

            if (asignaturasPorClave.TryGetValue(ValidadorInstantanea.ClaveCurso(curso.Codigo, curso.Seccion, curso.Periodo), out var porClave))
            {
                if (asignaturaVinculada.ContainsKey(porClave.Id) || !asignaturasReclamadas.Add(porClave.Id))
                {
                    cursosOmitidos++;
                    Error(CodigosSincronizacion.VinculoExistente, EntidadesSincronizacion.Curso, id, "La asignatura con el mismo código, sección y periodo ya está vinculada con otro curso externo.");
                    return;
                }

                cursosVinculados++;
                vinculosNuevos.Add(new VinculoNuevo(TipoEntidadExterna.Asignatura, porClave.Id, id));
                DiferenciasCurso(curso, porClave, porVinculo: false);
                cursos[id] = new Resuelta(ReferenciaEntidad.Existente(porClave.Id), porClave.Activa);
                return;
            }

            if (!docentesPorEmail.TryGetValue(ValidadorInstantanea.NormalizarEmail(curso.EmailDocente), out var docente))
            {
                cursosOmitidos++;
                Error(CodigosSincronizacion.DocenteNoEncontrado, EntidadesSincronizacion.Curso, id, "El docente del curso no corresponde a ningún docente registrado; se omiten el curso y sus inscripciones.");
                return;
            }

            cursosCreados++;
            asignaturasNuevas.Add(new AsignaturaNueva(id, curso.Codigo.Trim(), curso.Nombre.Trim(), curso.Seccion.Trim(), curso.Periodo.Trim(), docente.Id));
            cursos[id] = new Resuelta(ReferenciaEntidad.Nueva(id), Activa: true);
        }

        // Regla 3: estudiantes.
        private void ResolverEstudiante(EstudianteExterno estudiante)
        {
            var id = estudiante.IdExterno.Trim();
            if (vinculoEstudiante.TryGetValue(id, out var estudianteId))
            {
                if (!estudiantesPorId.TryGetValue(estudianteId, out var vinculado) || !estudiantesReclamados.Add(estudianteId))
                {
                    estOmitidos++;
                    Error(CodigosSincronizacion.VinculoInvalido, EntidadesSincronizacion.Estudiante, id, "El vínculo del estudiante apunta a un estudiante que ya no existe.");
                    return;
                }

                estSinCambios++;
                DiferenciasEstudiante(estudiante, vinculado);
                estudiantes[id] = new Resuelta(ReferenciaEntidad.Existente(vinculado.Id), vinculado.Activo);
                return;
            }

            estudiantesPorCuenta.TryGetValue(estudiante.NumeroCuenta.Trim(), out var porCuenta);
            estudiantesPorEmail.TryGetValue(ValidadorInstantanea.NormalizarEmail(estudiante.EmailInstitucional), out var porEmail);
            if (porCuenta is not null && porEmail is not null && porCuenta.Id != porEmail.Id)
            {
                estOmitidos++;
                estudiantesProtegidos.Add(porCuenta.Id);
                estudiantesProtegidos.Add(porEmail.Id);
                Error(CodigosSincronizacion.ConflictoIdentidad, EntidadesSincronizacion.Estudiante, id, "El número de cuenta y el correo institucional corresponden a estudiantes distintos.");
                return;
            }

            var encontrado = porCuenta ?? porEmail;
            if (encontrado is not null)
            {
                if (estudianteVinculado.ContainsKey(encontrado.Id) || !estudiantesReclamados.Add(encontrado.Id))
                {
                    estOmitidos++;
                    estudiantesProtegidos.Add(encontrado.Id);
                    Error(CodigosSincronizacion.VinculoExistente, EntidadesSincronizacion.Estudiante, id, "El estudiante local ya está vinculado con otro estudiante externo.");
                    return;
                }

                estVinculados++;
                vinculosNuevos.Add(new VinculoNuevo(TipoEntidadExterna.Estudiante, encontrado.Id, id));
                DiferenciasEstudiante(estudiante, encontrado);
                estudiantes[id] = new Resuelta(ReferenciaEntidad.Existente(encontrado.Id), encontrado.Activo);
                return;
            }

            estCreados++;
            estudiantesNuevos.Add(new EstudianteNuevo(
                id,
                estudiante.NumeroCuenta.Trim(),
                estudiante.NombreCompleto.Trim(),
                ValidadorInstantanea.NormalizarEmail(estudiante.EmailInstitucional)));
            estudiantes[id] = new Resuelta(ReferenciaEntidad.Nueva(id), Activa: true);
        }

        // Reglas 5 y 6: matrículas de un curso, retiros y umbral.
        private void PlanificarMatriculas(string idCurso, List<InscripcionExterna> inscripciones)
        {
            if (!cursos.TryGetValue(idCurso, out var curso))
            {
                // Curso omitido: se omiten también sus inscripciones (el error ya está en el curso).
                matOmitidas += inscripciones.Count;
                return;
            }

            IReadOnlyDictionary<int, MatriculaLocal> locales = curso.Referencia.Id is { } asignaturaId
                && matriculasPorAsignatura.TryGetValue(asignaturaId, out var delCurso)
                    ? delCurso
                    : new Dictionary<int, MatriculaLocal>();

            var candidatos = new List<int>();
            var presentes = new HashSet<int>();
            var idsInscripciones = new HashSet<string>(inscripciones.Select(i => i.IdExterno.Trim()), Comparador);

            foreach (var inscripcion in inscripciones)
            {
                var idInscripcion = inscripcion.IdExterno.Trim();
                if (!estudiantes.TryGetValue(inscripcion.IdEstudianteExterno.Trim(), out var estudiante))
                {
                    // Estudiante omitido (el error ya está en el estudiante).
                    matOmitidas++;
                    continue;
                }

                MatriculaLocal? matricula = null;
                if (estudiante.Referencia.Id is { } estudianteId)
                {
                    presentes.Add(estudianteId);
                    locales.TryGetValue(estudianteId, out matricula);
                }

                if (inscripcion.Activa)
                {
                    PlanificarActiva(idInscripcion, curso, estudiante, matricula);
                }
                else if (matricula is { Estado: EstadoMatricula.Activa, Administrada: true })
                {
                    candidatos.Add(matricula.Id);
                }
                else
                {
                    // Inactiva sin matrícula, ya retirada o manual: no se toca.
                    matSinCambios++;
                }
            }

            // Ausentes: matrículas administradas activas de un curso presente cuyo estudiante no aparece en él.
            foreach (var m in locales.Values)
            {
                if (m is { Estado: EstadoMatricula.Activa, Administrada: true }
                    && !presentes.Contains(m.EstudianteId)
                    && !estudiantesProtegidos.Contains(m.EstudianteId)
                    && !idsInscripciones.Contains(m.IdExternoVinculo!))
                {
                    candidatos.Add(m.Id);
                }
            }

            if (candidatos.Count == 0)
            {
                return;
            }

            var administradasActivas = locales.Values.Count(m => m is { Estado: EstadoMatricula.Activa, Administrada: true });
            if (umbral.Bloquea(candidatos.Count, administradasActivas))
            {
                matOmitidas += candidatos.Count;
                advertencias.Add(new IncidenciaSincronizacion(
                    CodigosSincronizacion.RetiroMasivoBloqueado,
                    EntidadesSincronizacion.Curso,
                    idCurso,
                    $"Se cancelaron {candidatos.Count} retiros de {administradasActivas} matrículas administradas activas: superan el umbral de protección."));
                return;
            }

            matRetiradas += candidatos.Count;
            retirar.AddRange(candidatos);
        }

        private void PlanificarActiva(string idInscripcion, Resuelta curso, Resuelta estudiante, MatriculaLocal? matricula)
        {
            if (matricula is { Estado: EstadoMatricula.Activa })
            {
                // Ya activa (administrada o manual): no se "adopta" una matrícula manual.
                matSinCambios++;
                return;
            }

            if (!curso.Activa || !estudiante.Activa)
            {
                matOmitidas++;
                Error(CodigosSincronizacion.EntidadInactiva, EntidadesSincronizacion.Inscripcion, idInscripcion, "La asignatura o el estudiante están inactivos localmente.");
                return;
            }

            if (matricula is null)
            {
                if (vinculoMatricula.ContainsKey(idInscripcion))
                {
                    matOmitidas++;
                    Error(CodigosSincronizacion.VinculoExistente, EntidadesSincronizacion.Inscripcion, idInscripcion, "El identificador externo de la inscripción ya está vinculado con otra matrícula.");
                    return;
                }

                matCreadas++;
                matriculasNuevas.Add(new MatriculaNueva(idInscripcion, curso.Referencia, estudiante.Referencia));
                return;
            }

            if (matricula.Administrada)
            {
                matReactivadas++;
                reactivar.Add(matricula.Id);
                return;
            }

            matOmitidas++;
            advertencias.Add(new IncidenciaSincronizacion(
                CodigosSincronizacion.MatriculaManualRetirada,
                EntidadesSincronizacion.Inscripcion,
                idInscripcion,
                "La matrícula está retirada y se creó a mano: no se reactiva."));
        }

        private void DiferenciasCurso(CursoExterno curso, AsignaturaLocal local, bool porVinculo)
        {
            var campos = new List<string>();
            if (porVinculo)
            {
                Distinto(curso.Codigo, local.Codigo, "código", campos, ignorarMayusculas: true);
                Distinto(curso.Seccion, local.Seccion, "sección", campos, ignorarMayusculas: true);
                Distinto(curso.Periodo, local.Periodo, "periodo", campos, ignorarMayusculas: true);
            }

            Distinto(curso.Nombre, local.Nombre, "nombre", campos, ignorarMayusculas: false);
            Distinto(curso.EmailDocente, local.EmailDocente, "docente", campos, ignorarMayusculas: true);
            Diferencia(EntidadesSincronizacion.Curso, curso.IdExterno.Trim(), campos);
        }

        private void DiferenciasEstudiante(EstudianteExterno estudiante, EstudianteLocal local)
        {
            var campos = new List<string>();
            Distinto(estudiante.NumeroCuenta, local.NumeroCuenta, "número de cuenta", campos, ignorarMayusculas: true);
            Distinto(estudiante.NombreCompleto, local.NombreCompleto, "nombre", campos, ignorarMayusculas: false);
            Distinto(estudiante.EmailInstitucional, local.EmailInstitucional, "correo institucional", campos, ignorarMayusculas: true);
            Diferencia(EntidadesSincronizacion.Estudiante, estudiante.IdExterno.Trim(), campos);
        }

        private static void Distinto(string origen, string local, string campo, List<string> campos, bool ignorarMayusculas)
        {
            var comparacion = ignorarMayusculas ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(origen.Trim(), local.Trim(), comparacion))
            {
                campos.Add(campo);
            }
        }

        private void Diferencia(string entidad, string idExterno, List<string> campos)
        {
            if (campos.Count > 0)
            {
                advertencias.Add(new IncidenciaSincronizacion(
                    CodigosSincronizacion.DiferenciaDatos,
                    entidad,
                    idExterno,
                    $"Los datos del origen difieren en: {string.Join(", ", campos)}. No se aplicaron cambios."));
            }
        }

        private void Error(string codigo, string entidad, string idExterno, string detalle)
            => errores.Add(new IncidenciaSincronizacion(codigo, entidad, idExterno, detalle));
    }

    /// <summary>Entidad local resuelta para un elemento de la instantánea.</summary>
    private sealed record Resuelta(ReferenciaEntidad Referencia, bool Activa);
}
