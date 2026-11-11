using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>(b) Los índices únicos rechazan duplicados (SqlException 2601/2627). Todo dentro de la transacción.</summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class DuplicadosTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    [Fact]
    public void Usuario_EmailRepetido_SeRechaza()
    {
        Db.Usuarios.Add(new Usuario("docente01@demo.aulacheck.test", "hash-qa", "[QA] Duplicado", RolUsuario.Docente, Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Usuarios_Email");
    }

    [Fact]
    public void Usuario_EmailRepetidoConOtrasMayusculas_SeRechaza()
    {
        // El dominio normaliza a minúsculas, así que el duplicado llega igual a la base.
        Db.Usuarios.Add(new Usuario("DOCENTE01@Demo.AulaCheck.Test", "hash-qa", "[QA] Duplicado", RolUsuario.Docente, Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Usuarios_Email");
    }

    [Fact]
    public void Estudiante_NumeroCuentaRepetido_SeRechaza()
    {
        Db.Estudiantes.Add(new Estudiante("DEMO-0001", "[QA] Duplicado", $"qa-{Unico()}@demo.aulacheck.test"));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Estudiantes_NumeroCuenta");
    }

    [Fact]
    public void Estudiante_EmailInstitucionalRepetido_SeRechaza()
    {
        var email = Db.Estudiantes.AsNoTracking().Where(e => e.NumeroCuenta == "DEMO-0001").Select(e => e.EmailInstitucional).Single();
        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Duplicado", email));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Estudiantes_EmailInstitucional");
    }

    [Fact]
    public void Matricula_AsignaturaYEstudianteRepetidos_SeRechaza()
    {
        Db.Matriculas.Add(new Matricula(AsignaturaId("DEMO-PM1"), EstudianteId("DEMO-0001"), Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Matriculas_AsignaturaId_EstudianteId");
    }

    [Fact]
    public void Asistencia_SesionYEstudianteRepetidos_SeRechaza()
    {
        var sesionId = SesionFinalizadaId();
        var estudianteId = EstudianteId("DEMO-0001");
        Db.Asistencias.Add(new Asistencia(sesionId, estudianteId, EstadoAsistencia.Presente, Base, Base.AddMinutes(90), 89m, 98.89m, 0, Base));
        Db.SaveChanges();

        Db.Asistencias.Add(new Asistencia(sesionId, estudianteId, EstadoAsistencia.Ausente, null, null, 0m, 0m, 0, Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Asistencias_SesionClaseId_EstudianteId");
    }

    [Fact]
    public void Participacion_MismaSesionEstudianteYEntrada_SeRechaza()
    {
        var existente = Db.Participaciones.AsNoTracking().OrderBy(p => p.Id).First();
        Db.Participaciones.Add(new Participacion(existente.SesionClaseId, existente.EstudianteId, existente.EntradaUtc, existente.EntradaUtc.AddMinutes(1)));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Participaciones_SesionClaseId_EstudianteId_EntradaUtc");
    }

    [Fact]
    public void EventoParticipante_ClaveIdempotenciaRepetida_SeRechaza()
    {
        var existente = Db.EventosParticipante.AsNoTracking().OrderBy(e => e.Id).First();
        Db.EventosParticipante.Add(new EventoParticipante(
            existente.ReunionVirtualId,
            existente.IdParticipanteExterno,
            existente.NombreMostrado,
            existente.Email,
            existente.TipoEvento,
            existente.OcurridoEnUtc,
            Base,
            existente.ClaveIdempotencia));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_EventosParticipante_ClaveIdempotencia");
    }

    [Fact]
    public void VinculoExterno_ProveedorTipoEIdExternoRepetidos_SeRechaza()
    {
        var existente = Db.VinculosExternos.AsNoTracking().OrderBy(v => v.Id).First();
        // Otra entidad (Id muy alto, sin FK física) con el mismo Id externo.
        Db.VinculosExternos.Add(new VinculoExterno(existente.Proveedor, existente.TipoEntidad, 999_999, existente.IdExterno));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_VinculosExternos_Proveedor_TipoEntidad_IdExterno");
    }

    [Fact]
    public void VinculoExterno_ProveedorTipoYEntidadRepetidos_SeRechaza()
    {
        var existente = Db.VinculosExternos.AsNoTracking().OrderBy(v => v.Id).First();
        Db.VinculosExternos.Add(new VinculoExterno(existente.Proveedor, existente.TipoEntidad, existente.EntidadId, "SIM-QA-" + Unico()));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_VinculosExternos_Proveedor_TipoEntidad_EntidadId");
    }

    [Fact]
    public void ReunionVirtual_SegundaReunionParaLaMismaSesion_SeRechaza()
    {
        Db.ReunionesVirtuales.Add(new ReunionVirtual(SesionFinalizadaId(), "ZoomSimulator", "SIM-ZOOM-QA-" + Unico(), Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_ReunionesVirtuales_SesionClaseId");
    }

    [Fact]
    public void ReunionVirtual_ProveedorEIdExternoRepetidos_SeRechaza()
    {
        var sesion = CrearSesionDePrueba();
        Db.ReunionesVirtuales.Add(new ReunionVirtual(sesion.Id, "ZoomSimulator", "SIM-ZOOM-DEMO-PM1-S01", Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_ReunionesVirtuales_Proveedor_IdReunionExterna");
    }

    [Fact]
    public void Asignatura_CodigoSeccionYPeriodoRepetidos_SeRechaza()
    {
        var docenteId = Db.Docentes.AsNoTracking().OrderBy(d => d.Id).Select(d => d.Id).First();
        Db.Asignaturas.Add(new Asignatura("DEMO-PM1", "[QA] Duplicada", "DEMO", "2026-III", docenteId));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Asignaturas_Codigo_Seccion_Periodo");
    }

    [Fact]
    public void Asignatura_MismoCodigoEnOtraSeccion_SePermite()
    {
        var docenteId = Db.Docentes.AsNoTracking().OrderBy(d => d.Id).Select(d => d.Id).First();
        Db.Asignaturas.Add(new Asignatura("DEMO-PM1", "[QA] Otra sección", "QA", "2026-III", docenteId));

        Db.SaveChanges();

        Assert.Equal(2, Db.Asignaturas.Count(a => a.Codigo == "DEMO-PM1"));
    }

    [Fact]
    public void Docente_CodigoEmpleadoRepetido_SeRechaza()
    {
        var usuario = new Usuario($"qa-{Unico()}@demo.aulacheck.test", "hash-qa", "[QA] Docente", RolUsuario.Docente, Base);
        Db.Usuarios.Add(usuario);
        Db.SaveChanges();
        Db.Docentes.Add(new Docente(usuario.Id, "DEMO-D01"));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Docentes_CodigoEmpleado");
    }
}
