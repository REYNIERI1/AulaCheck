using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Enums;
using AulaCheck.Pruebas.Compartido;
using static AulaCheck.UnitTests.Integraciones.Canvas;

namespace AulaCheck.UnitTests.Integraciones;

/// <summary>
/// Fase 5: <see cref="PlanificadorSincronizacion"/> (puro) con estados locales falsos. Reglas 2 a 6 del contrato y
/// las "Precisiones de la Fase 5" (conteos de sinCambios y omitidas, umbral, estudiantes protegidos).
/// </summary>
public sealed class PlanificadorSincronizacionTests
{
    private static readonly CursoExterno C1 = Curso("C-1");
    private static readonly EstudianteExterno U1 = Est("U-1", "CTA-1", "u1@x.test");

    private static void Resumen(PlanSincronizacion p, (int, int, int, int) cursos, (int, int, int, int) estudiantes, (int, int, int, int, int) matriculas)
    {
        var r = p.Resumen;
        Assert.Equal(cursos, (r.Cursos.Creados, r.Cursos.Vinculados, r.Cursos.SinCambios, r.Cursos.Omitidos));
        Assert.Equal(estudiantes, (r.Estudiantes.Creados, r.Estudiantes.Vinculados, r.Estudiantes.SinCambios, r.Estudiantes.Omitidos));
        Assert.Equal(matriculas, (r.Matriculas.Creadas, r.Matriculas.Reactivadas, r.Matriculas.Retiradas, r.Matriculas.SinCambios, r.Matriculas.Omitidas));
    }

    private static IncidenciaSincronizacion Error(PlanSincronizacion p, string codigo)
        => Assert.Single(p.Errores, e => e.Codigo == codigo);

    private static IncidenciaSincronizacion Advertencia(PlanSincronizacion p, string codigo)
        => Assert.Single(p.Advertencias, e => e.Codigo == codigo);

    private static void SinPersonales(PlanSincronizacion p, params string[] valores)
    {
        foreach (var i in p.Errores.Concat(p.Advertencias))
        {
            Assert.DoesNotContain("@", i.Detalle, StringComparison.Ordinal);
            foreach (var v in valores)
            {
                Assert.DoesNotContain(v, i.Detalle, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------- Regla 2: cursos

    [Fact]
    public void TodoNuevo_CreaAsignaturaEstudianteYMatriculaAdministrada()
    {
        var est = Est("U-1", " CTA-1 ", " U1@X.Test ", "  Ana  ");
        var p = Planificar(Instantanea([Curso("C-1", codigo: " IS1 ", docente: "DOC@X.TEST", nombre: " Ingeniería ", seccion: " A ")], [est], [Ins("I-1", "C-1", "U-1")]), new Local());

        // El correo del docente se empareja sin distinguir mayúsculas; los textos se recortan.
        Assert.Equal(new AsignaturaNueva("C-1", "IS1", "Ingeniería", "A", Periodo, DocenteId), Assert.Single(p.AsignaturasNuevas));
        var e = Assert.Single(p.EstudiantesNuevos);
        Assert.Equal(("U-1", "CTA-1", "Ana", "u1@x.test"), (e.IdExterno, e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional));
        var m = Assert.Single(p.MatriculasNuevas);
        Assert.Equal(ReferenciaEntidad.Nueva("C-1"), m.Asignatura);
        Assert.Equal(ReferenciaEntidad.Nueva("U-1"), m.Estudiante);
        Assert.Equal("I-1", m.IdExternoInscripcion);
        Assert.Empty(p.VinculosNuevos); // los vínculos de lo creado los registra el aplicador
        Assert.True(p.TieneCambios);
        Resumen(p, (1, 0, 0, 0), (1, 0, 0, 0), (1, 0, 0, 0, 0));
        Assert.Empty(p.Errores);
        Assert.Empty(p.Advertencias);
    }

    [Fact]
    public void CursoPorClaveNatural_SeVinculaSinModificar()
    {
        var local = new Local().Asignatura(3, codigo: "is1", seccion: "a", periodo: "2026-iii", nombre: "Curso IS1");
        var p = Planificar(Instantanea([C1]), local);
        Assert.Equal(new VinculoNuevo(TipoEntidadExterna.Asignatura, 3, "C-1"), Assert.Single(p.VinculosNuevos));
        Assert.Empty(p.AsignaturasNuevas);
        Resumen(p, (0, 1, 0, 0), (0, 0, 0, 0), (0, 0, 0, 0, 0));
        Assert.Empty(p.Advertencias); // por clave solo se comparan nombre y docente
    }

    [Fact]
    public void CursoPorClaveNatural_ConNombreDistinto_DiferenciaDatosSinSobrescribir()
    {
        var local = new Local().Asignatura(3, nombre: "Nombre local");
        var p = Planificar(Instantanea([Curso("C-1", nombre: "Nombre remoto")]), local);
        Assert.Single(p.VinculosNuevos);
        var adv = Advertencia(p, CodigosSincronizacion.DiferenciaDatos);
        Assert.Equal(("Curso", "C-1"), (adv.Entidad, adv.IdExterno));
        Assert.Contains("nombre", adv.Detalle, StringComparison.Ordinal);
        Assert.DoesNotContain("remoto", adv.Detalle, StringComparison.Ordinal);
        Assert.DoesNotContain("local", adv.Detalle, StringComparison.Ordinal);
    }

    [Fact]
    public void CursoVinculado_SinCambios_YDiferenciasComoAdvertencia()
    {
        var local = new Local().Asignatura(3, codigo: "OTRO", idExterno: "C-1", nombre: "X");
        var p = Planificar(Instantanea([Curso("C-1", docente: "otro@x.test")]), local);
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 1, 0), (0, 0, 0, 0), (0, 0, 0, 0, 0));
        var adv = Advertencia(p, CodigosSincronizacion.DiferenciaDatos);
        Assert.Contains("código", adv.Detalle, StringComparison.Ordinal);
        Assert.Contains("nombre", adv.Detalle, StringComparison.Ordinal);
        Assert.Contains("docente", adv.Detalle, StringComparison.Ordinal);
        SinPersonales(p);
    }

    [Fact]
    public void CursoPorClave_AsignaturaYaVinculadaConOtroId_VinculoExistente_YSeOmitenSusInscripciones()
    {
        var local = new Local().Asignatura(3, idExterno: "C-OTRO");
        var p = Planificar(Instantanea([C1], [U1], [Ins("I-1", "C-1", "U-1"), Ins("I-2", "C-1", "U-1", false)]) with { Totales = new(1, 1, 2) }, local);
        var e = Error(p, CodigosSincronizacion.VinculoExistente);
        Assert.Equal(("Curso", "C-1"), (e.Entidad, e.IdExterno));
        Assert.Empty(p.AsignaturasNuevas);
        Assert.Empty(p.MatriculasNuevas);
        Resumen(p, (0, 0, 0, 1), (1, 0, 0, 0), (0, 0, 0, 0, 2));
    }

    [Fact]
    public void VinculoHuerfanoDeAsignatura_VinculoInvalido_NoSeRecrea()
    {
        // El vínculo apunta a la asignatura 99, que ya no existe (VinculosExternos no tiene FK).
        var local = new Local().Vinculo(TipoEntidadExterna.Asignatura, 99, "C-1");
        var p = Planificar(Instantanea([C1], [U1], [Ins("I-1", "C-1", "U-1")]), local);
        var e = Error(p, CodigosSincronizacion.VinculoInvalido);
        Assert.Equal("C-1", e.IdExterno);
        Assert.Empty(p.AsignaturasNuevas);
        Assert.Empty(p.MatriculasNuevas);
        Resumen(p, (0, 0, 0, 1), (1, 0, 0, 0), (0, 0, 0, 0, 1));
    }

    [Fact]
    public void DocenteNoEncontrado_OmiteCursoEInscripciones_NuncaCreaDocente()
    {
        var p = Planificar(
            Instantanea([Curso("C-1", docente: "nadie@x.test")], [U1], [Ins("I-1", "C-1", "U-1"), Ins("I-2", "C-1", "U-1", false)]) with { Totales = new(1, 1, 2) },
            new Local());
        var e = Error(p, CodigosSincronizacion.DocenteNoEncontrado);
        Assert.Equal(("Curso", "C-1"), (e.Entidad, e.IdExterno));
        Assert.Empty(p.AsignaturasNuevas);
        Assert.Empty(p.MatriculasNuevas);
        Resumen(p, (0, 0, 0, 1), (1, 0, 0, 0), (0, 0, 0, 0, 2));
        SinPersonales(p, "nadie");
    }

    // ----------------------------------------------------------------------------------------- Regla 3: estudiantes

    [Fact]
    public void EstudiantePorNumeroDeCuenta_SeVincula()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "cta-1", "u1@x.test", nombre: "Nombre CTA-1");
        var p = Planificar(Instantanea([C1], [U1]), local);
        Assert.Equal(new VinculoNuevo(TipoEntidadExterna.Estudiante, 5, "U-1"), Assert.Single(p.VinculosNuevos));
        Assert.Empty(p.EstudiantesNuevos);
        Assert.Empty(p.Advertencias);
        Resumen(p, (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 0, 0));
    }

    [Fact]
    public void EstudiantePorCorreo_SeVincula_YLaCuentaDistintaEsAdvertencia()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "CTA-LOCAL", "U1@x.test");
        var p = Planificar(Instantanea([C1], [U1]), local);
        Assert.Equal(new VinculoNuevo(TipoEntidadExterna.Estudiante, 5, "U-1"), Assert.Single(p.VinculosNuevos));
        Assert.Contains("número de cuenta", Advertencia(p, CodigosSincronizacion.DiferenciaDatos).Detalle, StringComparison.Ordinal);
        SinPersonales(p, "CTA-LOCAL", "CTA-1");
    }

    [Fact]
    public void ConflictoDeIdentidad_SeOmiteConSusInscripciones_SinTocarANinguno()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1")
            .Estudiante(5, "CTA-1", "a@x.test")
            .Estudiante(6, "CTA-6", "u1@x.test");
        var p = Planificar(Instantanea([C1], [U1], [Ins("I-1", "C-1", "U-1")]), local);
        var e = Error(p, CodigosSincronizacion.ConflictoIdentidad);
        Assert.Equal(("Estudiante", "U-1"), (e.Entidad, e.IdExterno));
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 1, 0), (0, 0, 0, 1), (0, 0, 0, 0, 1));
        SinPersonales(p, "CTA-1", "CTA-6");
    }

    [Fact]
    public void EstudianteLocalYaVinculadoConOtroId_VinculoExistente()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "CTA-1", "u1@x.test", idExterno: "U-OTRO");
        var p = Planificar(Instantanea([C1], [U1], [Ins("I-1", "C-1", "U-1")]), local);
        Assert.Equal("U-1", Error(p, CodigosSincronizacion.VinculoExistente).IdExterno);
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 1, 0), (0, 0, 0, 1), (0, 0, 0, 0, 1));
    }

    [Fact]
    public void DosExternosQueApuntanAlMismoLocal_ElSegundoEsVinculoExistente()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "CTA-1", "u2@x.test");
        var p = Planificar(Instantanea([C1], [U1, Est("U-2", "CTA-2", "u2@x.test")]), local);
        Assert.Single(p.VinculosNuevos);
        Assert.Equal("U-2", Error(p, CodigosSincronizacion.VinculoExistente).IdExterno);
    }

    [Fact]
    public void VinculoHuerfanoDeEstudiante_VinculoInvalido_NoSeRecrea_NiSeVinculaPorCuenta()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Vinculo(TipoEntidadExterna.Estudiante, 77, "U-1");
        var p = Planificar(Instantanea([C1], [U1], [Ins("I-1", "C-1", "U-1"), Ins("I-2", "C-1", "U-1", false)]) with { Totales = new(1, 1, 2) }, local);
        Assert.Equal("U-1", Error(p, CodigosSincronizacion.VinculoInvalido).IdExterno);
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 1, 0), (0, 0, 0, 1), (0, 0, 0, 0, 2));
    }

    [Fact]
    public void EstudianteVinculado_ConDatosDistintos_DiferenciaDatos_SinOperaciones()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "CTA-X", "x@x.test", idExterno: "U-1", nombre: "Otro nombre");
        var p = Planificar(Instantanea([C1], [U1]), local);
        Assert.False(p.TieneCambios);
        var adv = Advertencia(p, CodigosSincronizacion.DiferenciaDatos);
        Assert.Contains("nombre", adv.Detalle, StringComparison.Ordinal);
        Assert.Contains("correo institucional", adv.Detalle, StringComparison.Ordinal);
        SinPersonales(p, "Otro nombre", "CTA-X", "CTA-1");
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 0, 0));
    }

    [Fact]
    public void NombreQueSoloDifiereEnMayusculas_EsDiferencia_CorreoYCuentaNo()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "cta-1", "U1@X.TEST", idExterno: "U-1", nombre: "nombre cta-1");
        var adv = Advertencia(Planificar(Instantanea([C1], [U1]), local), CodigosSincronizacion.DiferenciaDatos);
        Assert.Equal("Los datos del origen difieren en: nombre. No se aplicaron cambios.", adv.Detalle);
    }

    // ----------------------------------------------------------------------------------------- Regla 5: matrículas

    private static Local Base() => new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "CTA-1", "u1@x.test", idExterno: "U-1");

    private static PlanSincronizacion PlanUna(Local local, bool activa = true, bool incluirInscripcion = true)
        => Planificar(Instantanea([C1], [U1], incluirInscripcion ? [Ins("I-1", "C-1", "U-1", activa)] : []), local);

    [Fact]
    public void MatriculaInexistente_InscripcionActiva_SeCreaAdministrada()
    {
        var p = PlanUna(Base());
        var m = Assert.Single(p.MatriculasNuevas);
        Assert.Equal((ReferenciaEntidad.Existente(3), ReferenciaEntidad.Existente(5), "I-1"), (m.Asignatura, m.Estudiante, m.IdExternoInscripcion));
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (1, 0, 0, 0, 0));
    }

    [Fact]
    public void MatriculaManualActiva_InscripcionActiva_SinCambios_NoSeAdopta()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5));
        Assert.False(p.TieneCambios);
        Assert.DoesNotContain(p.VinculosNuevos, v => v.Tipo == TipoEntidadExterna.Matricula);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 1, 0));
    }

    [Fact]
    public void MatriculaManualActiva_InscripcionInactiva_NoSeRetira()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5), activa: false);
        Assert.Empty(p.MatriculasARetirar);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 1, 0));
    }

    [Fact]
    public void MatriculaManualActiva_Ausente_NoSeRetira()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5), incluirInscripcion: false);
        Assert.Empty(p.MatriculasARetirar);
        Assert.False(p.TieneCambios);
    }

    [Fact]
    public void MatriculaManualRetirada_InscripcionActiva_NoSeReactiva_AdvertenciaYOmitida()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5, EstadoMatricula.Retirada));
        Assert.Empty(p.MatriculasAReactivar);
        Assert.Empty(p.MatriculasNuevas);
        Assert.Equal("I-1", Advertencia(p, CodigosSincronizacion.MatriculaManualRetirada).IdExterno);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 0, 1));
    }

    [Fact]
    public void MatriculaAdministradaRetirada_InscripcionActiva_SeReactiva()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5, EstadoMatricula.Retirada, "I-1"));
        Assert.Equal(new[] { 10 }, p.MatriculasAReactivar);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 1, 0, 0, 0));
    }

    [Fact]
    public void MatriculaAdministradaActiva_InscripcionActiva_SinCambios()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5, EstadoMatricula.Activa, "I-1"));
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 1, 0));
    }

    [Fact]
    public void MatriculaAdministradaActiva_InscripcionInactiva_SeRetira()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5, EstadoMatricula.Activa, "I-1"), activa: false);
        Assert.Equal(new[] { 10 }, p.MatriculasARetirar);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 1, 0, 0));
    }

    [Fact]
    public void MatriculaAdministradaActiva_AusenteEnCursoPresente_SeRetira()
    {
        var p = PlanUna(Base().Matricula(10, 3, 5, EstadoMatricula.Activa, "I-1"), incluirInscripcion: false);
        Assert.Equal(new[] { 10 }, p.MatriculasARetirar);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 1, 0, 0));
    }

    [Theory]
    [InlineData(false)] // retirada administrada
    [InlineData(true)] // retirada manual
    public void InscripcionInactiva_ConMatriculaYaRetirada_SinCambios(bool manual)
    {
        var p = PlanUna(Base().Matricula(10, 3, 5, EstadoMatricula.Retirada, manual ? null : "I-1"), activa: false);
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 1, 0));
    }

    [Fact]
    public void InscripcionInactiva_SinMatricula_SinCambios_NoCrea()
    {
        var p = PlanUna(Base(), activa: false);
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 1, 0));
    }

    [Fact]
    public void InscripcionInactiva_DeEstudianteNuevo_SinCambios_NoCrea()
    {
        var p = Planificar(Instantanea([C1], [U1], [Ins("I-1", "C-1", "U-1", false)]), new Local().Asignatura(3, idExterno: "C-1"));
        Assert.Empty(p.MatriculasNuevas);
        Resumen(p, (0, 0, 1, 0), (1, 0, 0, 0), (0, 0, 0, 1, 0));
    }

    [Fact]
    public void AsignaturaInactiva_InscripcionActivaSinMatricula_EntidadInactiva()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1", activa: false).Estudiante(5, "CTA-1", "u1@x.test", idExterno: "U-1");
        var p = PlanUna(local);
        var e = Error(p, CodigosSincronizacion.EntidadInactiva);
        Assert.Equal(("Inscripcion", "I-1"), (e.Entidad, e.IdExterno));
        Assert.Empty(p.MatriculasNuevas);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 0, 1));
    }

    [Fact]
    public void EstudianteInactivo_AdministradaRetirada_NoSeReactiva_EntidadInactiva()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Estudiante(5, "CTA-1", "u1@x.test", idExterno: "U-1", activo: false)
            .Matricula(10, 3, 5, EstadoMatricula.Retirada, "I-1");
        var p = PlanUna(local);
        Error(p, CodigosSincronizacion.EntidadInactiva);
        Assert.Empty(p.MatriculasAReactivar);
    }

    [Fact]
    public void MatriculaActiva_ConEntidadInactiva_SinCambios()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1", activa: false).Estudiante(5, "CTA-1", "u1@x.test", idExterno: "U-1", activo: false)
            .Matricula(10, 3, 5);
        var p = PlanUna(local);
        Assert.Empty(p.Errores);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 1, 0));
    }

    [Fact]
    public void IdDeInscripcionYaVinculadoConOtraMatricula_VinculoExistente()
    {
        var local = Base().Vinculo(TipoEntidadExterna.Matricula, 500, "I-1");
        var p = PlanUna(local);
        Assert.Equal("I-1", Error(p, CodigosSincronizacion.VinculoExistente).IdExterno);
        Assert.Empty(p.MatriculasNuevas);
        Resumen(p, (0, 0, 1, 0), (0, 0, 1, 0), (0, 0, 0, 0, 1));
    }

    [Fact]
    public void CursoAusenteDeLaInstantanea_NoSufreRetiros()
    {
        var local = Base().Asignatura(4, codigo: "OTRO", idExterno: "C-AUSENTE")
            .Matricula(10, 4, 5, EstadoMatricula.Activa, "I-9")
            .Matricula(11, 3, 5, EstadoMatricula.Activa, "I-1");
        var p = PlanUna(local);
        Assert.Empty(p.MatriculasARetirar);
        Assert.False(p.TieneCambios);
    }

    [Fact]
    public void EstudianteOmitidoPorConflicto_QuedaProtegido_SusMatriculasNoSeRetiran()
    {
        // El estudiante local 5 tiene una matrícula administrada en C-1. En la instantánea, U-9 trae su cuenta y el
        // correo del estudiante 6: conflicto. El 5 no aparece en C-1 por ningún otro camino: sin la protección, se retiraría.
        var local = new Local().Asignatura(3, idExterno: "C-1")
            .Estudiante(5, "CTA-5", "e5@x.test")
            .Estudiante(6, "CTA-6", "e6@x.test")
            .Matricula(10, 3, 5, EstadoMatricula.Activa, "I-5")
            .Matricula(11, 3, 6, EstadoMatricula.Activa, "I-6");
        var p = Planificar(Instantanea([C1], [Est("U-9", "CTA-5", "e6@x.test")], [Ins("I-9", "C-1", "U-9")]), local);
        Error(p, CodigosSincronizacion.ConflictoIdentidad);
        Assert.Empty(p.MatriculasARetirar);
        Resumen(p, (0, 0, 1, 0), (0, 0, 0, 1), (0, 0, 0, 0, 1));
    }

    [Fact]
    public void EstudianteOmitidoPorVinculoExistente_QuedaProtegido()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1")
            .Estudiante(5, "CTA-5", "e5@x.test", idExterno: "U-VIEJO")
            .Matricula(10, 3, 5, EstadoMatricula.Activa, "I-5");
        var p = Planificar(Instantanea([C1], [Est("U-9", "CTA-5", "e5@x.test")], [Ins("I-9", "C-1", "U-9")]), local);
        Error(p, CodigosSincronizacion.VinculoExistente);
        Assert.Empty(p.MatriculasARetirar);
    }

    // ------------------------------------------------------------------------------------- Regla 6: umbral por curso

    /// <summary>Curso con <paramref name="administradas"/> matrículas administradas activas; <paramref name="retiros"/> pasan a inactivas.</summary>
    private static PlanSincronizacion Umbral(int administradas, int retiros, UmbralRetiro? umbral = null, int ausentes = 0)
    {
        var local = new Local().Asignatura(3, idExterno: "C-1");
        var estudiantes = new List<EstudianteExterno>();
        var inscripciones = new List<InscripcionExterna>();
        for (var i = 1; i <= administradas; i++)
        {
            local.Estudiante(i, $"CTA-{i}", $"e{i}@x.test", idExterno: $"U-{i}").Matricula(100 + i, 3, i, EstadoMatricula.Activa, $"I-{i}");
            estudiantes.Add(Est($"U-{i}", $"CTA-{i}", $"e{i}@x.test"));
            if (i > administradas - ausentes)
            {
                continue;
            }

            inscripciones.Add(Ins($"I-{i}", "C-1", $"U-{i}", activa: i > retiros));
        }

        return Planificar(Instantanea([C1], estudiantes, inscripciones), local, umbral);
    }

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(2, 1, false)] // 50 %: no lo supera
    [InlineData(2, 2, false)] // 100 %, pero no son más de 2
    [InlineData(3, 3, true)]
    [InlineData(4, 3, true)]
    [InlineData(5, 3, true)] // 60 % y más de 2
    [InlineData(6, 3, false)] // el 50 % justo no lo supera
    [InlineData(7, 3, false)]
    [InlineData(8, 4, false)]
    [InlineData(8, 5, true)]
    [InlineData(10, 5, false)]
    [InlineData(10, 6, true)]
    public void UmbralPorDefecto_LimitesExactos(int administradas, int retiros, bool bloquea)
    {
        var p = Umbral(administradas, retiros);
        if (bloquea)
        {
            Assert.Empty(p.MatriculasARetirar);
            var adv = Advertencia(p, CodigosSincronizacion.RetiroMasivoBloqueado);
            Assert.Equal(("Curso", "C-1"), (adv.Entidad, adv.IdExterno));
            Resumen(p, (0, 0, 1, 0), (0, 0, administradas, 0), (0, 0, 0, administradas - retiros, retiros));
        }
        else
        {
            Assert.Equal(retiros, p.MatriculasARetirar.Count);
            Assert.DoesNotContain(p.Advertencias, a => a.Codigo == CodigosSincronizacion.RetiroMasivoBloqueado);
            Resumen(p, (0, 0, 1, 0), (0, 0, administradas, 0), (0, 0, retiros, administradas - retiros, 0));
        }
    }

    [Fact]
    public void Umbral_CuentaInactivasYAusentesJuntas()
    {
        // 5 administradas: 2 inactivas + 1 ausente = 3 retiros (60 %) → bloqueado.
        var p = Umbral(5, 2, ausentes: 1);
        Assert.Empty(p.MatriculasARetirar);
        Assert.Equal(3, p.Resumen.Matriculas.Omitidas);
        Assert.Contains("3 retiros de 5", Advertencia(p, CodigosSincronizacion.RetiroMasivoBloqueado).Detalle, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, 0, 3, 3, false)]
    [InlineData(0, 0, 1, 1, true)]
    [InlineData(50, 5, 6, 6, true)]
    [InlineData(50, 5, 6, 5, false)]
    public void UmbralConfigurado(int porcentaje, int minimo, int administradas, int retiros, bool bloquea)
    {
        var p = Umbral(administradas, retiros, new UmbralRetiro(porcentaje, minimo));
        Assert.Equal(bloquea, p.MatriculasARetirar.Count == 0);
    }

    [Fact]
    public void UnCursoBloqueado_NoImpideLosRetirosDeOtro()
    {
        var local = new Local().Asignatura(3, idExterno: "C-1").Asignatura(4, codigo: "BD1", idExterno: "C-2");
        var estudiantes = new List<EstudianteExterno>();
        var ins = new List<InscripcionExterna>();
        for (var i = 1; i <= 3; i++)
        {
            local.Estudiante(i, $"CTA-{i}", $"e{i}@x.test", idExterno: $"U-{i}")
                .Matricula(100 + i, 3, i, EstadoMatricula.Activa, $"I-{i}")
                .Matricula(200 + i, 4, i, EstadoMatricula.Activa, $"J-{i}");
            estudiantes.Add(Est($"U-{i}", $"CTA-{i}", $"e{i}@x.test"));
            ins.Add(Ins($"I-{i}", "C-1", $"U-{i}", activa: false)); // C-1: 3 de 3 → bloqueado
            ins.Add(Ins($"J-{i}", "C-2", $"U-{i}", activa: i != 1)); // C-2: 1 de 3 → se retira
        }

        var p = Planificar(Instantanea([C1, Curso("C-2", codigo: "BD1")], estudiantes, ins), local);
        Assert.Equal(new[] { 201 }, p.MatriculasARetirar);
        Assert.Equal("C-1", Advertencia(p, CodigosSincronizacion.RetiroMasivoBloqueado).IdExterno);
    }

    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(3, 6, false)]
    [InlineData(3, 5, true)]
    [InlineData(3, 3, true)]
    [InlineData(int.MaxValue, int.MaxValue, true)]
    public void UmbralRetiro_Bloquea(int retiros, int administradas, bool esperado)
        => Assert.Equal(esperado, new UmbralRetiro(50, 2).Bloquea(retiros, administradas));

    [Theory]
    [InlineData(-1, 2, false)]
    [InlineData(101, 2, false)]
    [InlineData(50, -1, false)]
    [InlineData(0, 0, true)]
    [InlineData(100, 0, true)]
    public void ValidadorDeOpciones(int porcentaje, int minimo, bool valido)
    {
        var r = new SincronizacionCanvasOptionsValidator().Validate(null, new SincronizacionCanvasOptions { UmbralRetiroPorcentaje = porcentaje, UmbralRetiroMinimo = minimo });
        Assert.Equal(valido, r.Succeeded);
    }

    [Fact]
    public void OpcionesPorDefecto_50Y2()
    {
        var o = new SincronizacionCanvasOptions();
        Assert.Equal((50, 2), (o.UmbralRetiroPorcentaje, o.UmbralRetiroMinimo));
    }

    // ------------------------------------------------------------------- Datos reales del simulador e IDEMPOTENCIA

    [Fact]
    public async Task PrimeraSincronizacion2026III_SobreElEstadoDemo_ResumenDelReadme()
    {
        var inst = await LeerSimuladorAsync();
        var p = Planificar(inst, EstadoCanvasEnMemoria.Demo(inst));

        Resumen(p, (1, 0, 3, 1), (5, 0, 10, 0), (11, 0, 0, 23, 2)); // 23 = 22 demo + 4032 (inactiva sin matrícula)
        Assert.Equal("SIM-CANVAS-COURSE-1004", Assert.Single(p.AsignaturasNuevas).IdExterno);
        Assert.Equal(2, Assert.Single(p.AsignaturasNuevas).DocenteId);
        Assert.Equal(Enumerable.Range(3001, 5).Select(n => $"SIM-CANVAS-USER-{n}"), p.EstudiantesNuevos.Select(e => e.IdExterno));
        Assert.Equal(
            new[] { 4023, 4024, 4025, 4026, 4027, 4028, 4029, 4030, 4031, 4033, 4034 }.Select(n => $"SIM-CANVAS-ENR-{n}").Order(),
            p.MatriculasNuevas.Select(m => m.IdExternoInscripcion).Order());
        Assert.Empty(p.VinculosNuevos);
        Assert.Empty(p.MatriculasARetirar);
        Assert.Empty(p.MatriculasAReactivar);
        Assert.Equal("SIM-CANVAS-COURSE-1005", Error(p, CodigosSincronizacion.DocenteNoEncontrado).IdExterno);
        Assert.Single(p.Errores);
        Assert.Equal("SIM-CANVAS-USER-2010", Advertencia(p, CodigosSincronizacion.DiferenciaDatos).IdExterno);
        Assert.Single(p.Advertencias);
        SinPersonales(p, "DEMO-0", "DEMO-1", "Jorge");
    }

    [Fact]
    public async Task SinVinculosDemo_LosDemoSeVinculanPorClave()
    {
        var inst = await LeerSimuladorAsync();
        var demo = EstadoCanvasEnMemoria.Demo(inst);
        var p = Planificar(inst, demo with { Vinculos = [] });
        Resumen(p, (1, 3, 0, 1), (5, 10, 0, 0), (11, 0, 0, 23, 2));
        Assert.Equal(13, p.VinculosNuevos.Count);
    }

    [Fact]
    public async Task IdempotenciaPura_SegundaYTerceraPlanificacion_SinCambios()
    {
        var inst = await LeerSimuladorAsync();
        var estado = EstadoCanvasEnMemoria.Demo(inst);
        var p1 = Planificar(inst, estado);
        Assert.True(p1.TieneCambios);
        estado = EstadoCanvasEnMemoria.Aplicar(estado, p1, Proveedor);

        for (var vez = 2; vez <= 3; vez++)
        {
            var p = Planificar(inst, estado);
            Assert.False(p.TieneCambios);
            Assert.Empty(p.AsignaturasNuevas);
            Assert.Empty(p.EstudiantesNuevos);
            Assert.Empty(p.VinculosNuevos);
            Assert.Empty(p.MatriculasNuevas);
            Assert.Empty(p.MatriculasAReactivar);
            Assert.Empty(p.MatriculasARetirar);
            Resumen(p, (0, 0, 4, 1), (0, 0, 15, 0), (0, 0, 0, 34, 2));
            Assert.Equal(new[] { CodigosSincronizacion.DocenteNoEncontrado }, p.Errores.Select(e => e.Codigo));
            Assert.Equal(new[] { CodigosSincronizacion.DiferenciaDatos }, p.Advertencias.Select(e => e.Codigo));
            var siguiente = EstadoCanvasEnMemoria.Aplicar(estado, p, Proveedor);
            Assert.Equivalent(estado, siguiente, strict: true);
            estado = siguiente;
        }
    }

    [Fact]
    public void IdempotenciaPura_EstadoVacio()
    {
        var inst = Instantanea([C1, Curso("C-2", codigo: "BD1")], [U1, Est("U-2", "CTA-2", "u2@x.test")],
            [Ins("I-1", "C-1", "U-1"), Ins("I-2", "C-2", "U-1"), Ins("I-3", "C-2", "U-2", false)]);
        var estado = EstadoCanvasEnMemoria.Aplicar(new Local(), Planificar(inst, new Local()), Proveedor);
        var p = Planificar(inst, estado);
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 2, 0), (0, 0, 2, 0), (0, 0, 0, 3, 0));
    }

    [Fact]
    public async Task SecuenciaRetiroMasivo_YReactivacion_ConvergeSinCambios()
    {
        var porDefecto = await LeerSimuladorAsync();
        var retiro = await LeerSimuladorAsync(Escenario("retiro-masivo"));
        var estado = EstadoCanvasEnMemoria.Demo(porDefecto);
        estado = EstadoCanvasEnMemoria.Aplicar(estado, Planificar(porDefecto, estado), Proveedor);

        var p = Planificar(retiro, estado);
        Resumen(p, (0, 0, 4, 1), (0, 0, 15, 0), (0, 0, 4, 25, 7)); // README corregido (O5-2)
        Assert.Equal("SIM-CANVAS-COURSE-1004", Advertencia(p, CodigosSincronizacion.RetiroMasivoBloqueado).IdExterno);
        var retiradas = p.MatriculasARetirar.ToHashSet();
        Assert.DoesNotContain(1, retiradas); // matrícula manual 4001 (Id 1)
        estado = EstadoCanvasEnMemoria.Aplicar(estado, p, Proveedor);

        var repetido = Planificar(retiro, estado);
        Assert.False(repetido.TieneCambios);
        Resumen(repetido, (0, 0, 4, 1), (0, 0, 15, 0), (0, 0, 0, 28, 7));

        var reactivar = Planificar(porDefecto, estado);
        Assert.Equal(4, reactivar.Resumen.Matriculas.Reactivadas);
        Assert.Equal(retiradas.Order(), reactivar.MatriculasAReactivar.Order());
        estado = EstadoCanvasEnMemoria.Aplicar(estado, reactivar, Proveedor);
        Assert.False(Planificar(porDefecto, estado).TieneCambios);
    }

    [Fact]
    public async Task ConflictoIdentidad_DelEscenario_SobreElEstadoDemo()
    {
        // El estado demo se construye con el periodo por defecto: el escenario ya no trae a 2003 ni a 2004 (D5-1).
        var porDefecto = await LeerSimuladorAsync();
        var inst = await LeerSimuladorAsync(Escenario("conflicto-identidad"));
        var demo = EstadoCanvasEnMemoria.Demo(porDefecto);
        var p = Planificar(inst, demo);
        Resumen(p, (1, 0, 3, 1), (5, 0, 8, 1), (11, 0, 0, 18, 3));
        Assert.Equal("SIM-CANVAS-USER-3006", Error(p, CodigosSincronizacion.ConflictoIdentidad).IdExterno);
        Assert.Equal(new[] { CodigosSincronizacion.DocenteNoEncontrado, CodigosSincronizacion.ConflictoIdentidad }, p.Errores.Select(e => e.Codigo).Order(StringComparer.Ordinal).Reverse());
        Assert.Equal("SIM-CANVAS-USER-2010", Advertencia(p, CodigosSincronizacion.DiferenciaDatos).IdExterno);
        Assert.Empty(p.MatriculasARetirar); // 2003 y 2004 ausentes: sus matrículas son manuales y están protegidos
        SinPersonales(p, "DEMO-0003", "estudiante04");
    }

    [Fact]
    public async Task ConflictoIdentidad_DelEscenario_DespuesDelPeriodoPorDefecto()
    {
        var porDefecto = await LeerSimuladorAsync();
        var inst = await LeerSimuladorAsync(Escenario("conflicto-identidad"));
        var estado = EstadoCanvasEnMemoria.Demo(porDefecto);
        estado = EstadoCanvasEnMemoria.Aplicar(estado, Planificar(porDefecto, estado), Proveedor);
        var p = Planificar(inst, estado);
        Assert.False(p.TieneCambios);
        Resumen(p, (0, 0, 4, 1), (0, 0, 13, 1), (0, 0, 0, 29, 3));
    }

    [Fact]
    public void Planificar_ArgumentosNulos()
    {
        Assert.Throws<ArgumentNullException>(() => PlanificadorSincronizacion.Planificar(null!, EstadoLocalCanvas.Vacio, UmbralPorDefecto));
        Assert.Throws<ArgumentNullException>(() => PlanificadorSincronizacion.Planificar(Instantanea([C1]), null!, UmbralPorDefecto));
        Assert.Throws<ArgumentNullException>(() => PlanificadorSincronizacion.Planificar(Instantanea([C1]), EstadoLocalCanvas.Vacio, null!));
    }

    [Fact]
    public void ConsultaPara_ValoresDistintosRecortadosYNormalizados()
    {
        var inst = Instantanea([Curso(" C-1 ", docente: " DOC@X.TEST "), Curso("c-1 ", codigo: "BD1")], [Est("U-1", " CTA-1 ", " A@X.TEST ")]);
        var c = PlanificadorSincronizacion.ConsultaPara(inst, Proveedor, Periodo);
        Assert.Equal(new[] { "C-1" }, c.IdsCursos);
        Assert.Equal(new[] { "IS1", "BD1" }, c.CodigosCursos);
        Assert.Equal(new[] { "doc@x.test" }, c.EmailsDocentes);
        Assert.Equal(new[] { "CTA-1" }, c.NumerosCuenta);
        Assert.Equal(new[] { "a@x.test" }, c.EmailsEstudiantes);
    }
}
