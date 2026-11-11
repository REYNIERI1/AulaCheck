using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// (e) Las FK con NO ACTION rechazan huérfanos y borrados con dependientes (SqlException 547).
/// (f) Las tres cascadas previstas borran a los hijos. Los borrados se hacen con ExecuteDelete (DELETE directo en
/// SQL), para probar el comportamiento de la base y no el borrado en cascada del lado de EF.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class ClavesForaneasYCascadasTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    [Fact]
    public void Matricula_ConEstudianteInexistente_SeRechaza()
    {
        var inexistente = Db.Estudiantes.Max(e => e.Id) + 100_000;
        Db.Matriculas.Add(new Matricula(AsignaturaId(), inexistente, Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Restriccion, "FK_Matriculas_Estudiantes_EstudianteId");
    }

    [Fact]
    public void Matricula_ConAsignaturaInexistente_SeRechaza()
    {
        var inexistente = Db.Asignaturas.Max(a => a.Id) + 100_000;
        Db.Matriculas.Add(new Matricula(inexistente, EstudianteId("DEMO-0010"), Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Restriccion, "FK_Matriculas_Asignaturas_AsignaturaId");
    }

    [Fact]
    public void Estudiante_ConMatriculas_NoSePuedeBorrar()
    {
        // DEMO-0010 no tiene participaciones ni eventos: el único dependiente son sus matrículas.
        var estudianteId = EstudianteId("DEMO-0010");
        Assert.True(Db.Matriculas.Any(m => m.EstudianteId == estudianteId));

        SqlAssert.Falla(
            () => Db.Estudiantes.Where(e => e.Id == estudianteId).ExecuteDelete(),
            SqlAssert.Restriccion,
            "FK_Matriculas_Estudiantes_EstudianteId");
    }

    [Fact]
    public void Estudiante_ConMatriculas_NoSePuedeBorrarConSaveChanges()
    {
        var estudiante = Db.Estudiantes.Single(e => e.NumeroCuenta == "DEMO-0010");
        Db.Estudiantes.Remove(estudiante);

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Restriccion, "FK_Matriculas_Estudiantes_EstudianteId");
    }

    [Fact]
    public void Asignatura_ConSesiones_NoSePuedeBorrar()
    {
        // Asignatura nueva (sin matrículas) con una sesión: el único dependiente es la sesión.
        var docenteId = Db.Docentes.AsNoTracking().OrderBy(d => d.Id).Select(d => d.Id).First();
        var asignatura = new Asignatura("QA-" + Unico(), "[QA] Asignatura", "QA", "2030-I", docenteId);
        Db.Asignaturas.Add(asignatura);
        Db.SaveChanges();
        Db.SesionesClase.Add(new SesionClase(asignatura.Id, "[QA] Sesión", Base, Base.AddMinutes(60)));
        Db.SaveChanges();

        SqlAssert.Falla(
            () => Db.Asignaturas.Where(a => a.Id == asignatura.Id).ExecuteDelete(),
            SqlAssert.Restriccion,
            "FK_SesionesClase_Asignaturas_AsignaturaId");
    }

    [Fact]
    public void AsignaturaDemo_ConSesionesYMatriculas_NoSePuedeBorrar()
    {
        var asignaturaId = AsignaturaId("DEMO-PM1");

        SqlAssert.Falla(() => Db.Asignaturas.Where(a => a.Id == asignaturaId).ExecuteDelete(), SqlAssert.Restriccion, "FK_");
        Assert.Equal(1, Db.Asignaturas.Count(a => a.Id == asignaturaId));
    }

    [Fact]
    public void SesionConReunion_NoSePuedeBorrar()
    {
        var sesionId = SesionFinalizadaId();

        SqlAssert.Falla(
            () => Db.SesionesClase.Where(s => s.Id == sesionId).ExecuteDelete(),
            SqlAssert.Restriccion,
            "FK_ReunionesVirtuales_SesionesClase_SesionClaseId");
    }

    [Fact]
    public void Cascada_BorrarSesionBorraSusParticipaciones()
    {
        var sesion = CrearSesionDePrueba();
        var e1 = EstudianteId("DEMO-0001");
        var e2 = EstudianteId("DEMO-0002");
        Db.Participaciones.AddRange(
            new Participacion(sesion.Id, e1, Base, Base.AddMinutes(30)),
            new Participacion(sesion.Id, e1, Base.AddMinutes(35), Base.AddMinutes(90)),
            new Participacion(sesion.Id, e2, Base.AddMinutes(5)));
        Db.SaveChanges();
        Assert.Equal(3, Db.Participaciones.Count(p => p.SesionClaseId == sesion.Id));
        var totalAntes = Db.Participaciones.Count();

        var borradas = Db.SesionesClase.Where(s => s.Id == sesion.Id).ExecuteDelete();

        Assert.Equal(1, borradas);
        Assert.Equal(0, Db.Participaciones.Count(p => p.SesionClaseId == sesion.Id));
        Assert.Equal(totalAntes - 3, Db.Participaciones.Count());
    }

    [Fact]
    public void Cascada_BorrarAsistenciaBorraSusAjustes()
    {
        var docenteUsuarioId = Db.Docentes.AsNoTracking().OrderBy(d => d.Id).Select(d => d.UsuarioId).First();
        var asistencia = new Asistencia(SesionFinalizadaId(), EstudianteId("DEMO-0006"), EstadoAsistencia.Ausente, Base, Base.AddMinutes(35), 35m, 38.89m, 0, Base);
        Db.Asistencias.Add(asistencia);
        Db.SaveChanges();
        asistencia.AjustarManualmente(EstadoAsistencia.Justificado, "[QA] Constancia médica", docenteUsuarioId, Base.AddHours(1));
        asistencia.AjustarManualmente(EstadoAsistencia.Tarde, "[QA] Revisión", docenteUsuarioId, Base.AddHours(2));
        Db.SaveChanges();
        Assert.Equal(2, Db.AjustesAsistencia.Count(a => a.AsistenciaId == asistencia.Id));

        var borradas = Db.Asistencias.Where(a => a.Id == asistencia.Id).ExecuteDelete();

        Assert.Equal(1, borradas);
        Assert.Equal(0, Db.AjustesAsistencia.Count(a => a.AsistenciaId == asistencia.Id));
    }

    [Fact]
    public void Cascada_BorrarReunionBorraSusEventos()
    {
        var sesion = CrearSesionDePrueba();
        var reunion = CrearReunionDePrueba(sesion.Id);
        var prefijo = "QA:" + Unico();
        Db.EventosParticipante.AddRange(
            new EventoParticipante(reunion.Id, "SIM-P-QA1", "[QA] Participante", null, TipoEventoParticipante.Ingreso, Base, Base, prefijo + ":1"),
            new EventoParticipante(reunion.Id, "SIM-P-QA1", "[QA] Participante", null, TipoEventoParticipante.Salida, Base.AddMinutes(10), Base, prefijo + ":2"));
        Db.SaveChanges();
        Assert.Equal(2, Db.EventosParticipante.Count(e => e.ReunionVirtualId == reunion.Id));

        var borradas = Db.ReunionesVirtuales.Where(r => r.Id == reunion.Id).ExecuteDelete();

        Assert.Equal(1, borradas);
        Assert.Equal(0, Db.EventosParticipante.Count(e => e.ReunionVirtualId == reunion.Id));
        // La sesión NO se borra al borrar la reunión.
        Assert.Equal(1, Db.SesionesClase.Count(s => s.Id == sesion.Id));
    }

    [Fact]
    public void Evento_ConEstudianteIdentificado_ImpideBorrarAlEstudiante()
    {
        var sesion = CrearSesionDePrueba();
        var reunion = CrearReunionDePrueba(sesion.Id);
        var estudiante = new Estudiante("QA-" + Unico(), "[QA] Solo eventos", $"qa-{Unico()}@demo.aulacheck.test");
        Db.Estudiantes.Add(estudiante);
        Db.SaveChanges();
        var evento = new EventoParticipante(reunion.Id, "SIM-P-QA2", "[QA] X", null, TipoEventoParticipante.Ingreso, Base, Base, "QA:" + Unico());
        evento.IdentificarEstudiante(estudiante.Id);
        Db.EventosParticipante.Add(evento);
        Db.SaveChanges();

        SqlAssert.Falla(
            () => Db.Estudiantes.Where(e => e.Id == estudiante.Id).ExecuteDelete(),
            SqlAssert.Restriccion,
            "FK_EventosParticipante_Estudiantes_EstudianteId");
    }
}
