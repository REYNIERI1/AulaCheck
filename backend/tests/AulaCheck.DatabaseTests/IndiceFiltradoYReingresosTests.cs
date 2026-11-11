using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>(c) Índice único filtrado de Estudiantes.UsuarioId y (d) reingresos en Participaciones.</summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class IndiceFiltradoYReingresosTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    [Fact]
    public void Estudiantes_DosSinUsuario_SePermiten()
    {
        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Sin usuario A", $"qa-{Unico()}@demo.aulacheck.test"));
        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Sin usuario B", $"qa-{Unico()}@demo.aulacheck.test"));

        Db.SaveChanges();

        // Los 2 demo sin usuario (DEMO-0009, DEMO-0010) + los 2 nuevos.
        Assert.Equal(4, Db.Estudiantes.Count(e => e.UsuarioId == null));
    }

    [Fact]
    public void Estudiantes_DosConElMismoUsuario_SeRechaza()
    {
        var usuario = new Usuario($"qa-{Unico()}@demo.aulacheck.test", "hash-qa", "[QA] Estudiante", RolUsuario.Estudiante, Base);
        Db.Usuarios.Add(usuario);
        Db.SaveChanges();

        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Primero", $"qa-{Unico()}@demo.aulacheck.test", usuario.Id));
        Db.SaveChanges();

        // Contexto "limpio" (como una petición nueva de la API): así el INSERT llega a la base sin que EF lo altere.
        Db.ChangeTracker.Clear();
        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Segundo", $"qa-{Unico()}@demo.aulacheck.test", usuario.Id));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Estudiantes_UsuarioId");
    }

    /// <summary>
    /// HALLAZGO D-01 (caracterización del comportamiento actual). Si el usuario y su estudiante ya están rastreados
    /// en el mismo DbContext, agregar un segundo estudiante con el mismo UsuarioId NO falla: por la relación 1:1
    /// Usuario.Estudiante, EF "corrige" el grafo poniendo en NULL el UsuarioId del primer estudiante y guarda ambos.
    /// El índice único nunca llega a dispararse y el primer estudiante pierde su cuenta en silencio.
    /// </summary>
    [Fact]
    public void Hallazgo_EfDesvinculaEnSilencioAlPrimerEstudianteSiAmbosEstanRastreados()
    {
        var usuario = new Usuario($"qa-{Unico()}@demo.aulacheck.test", "hash-qa", "[QA] Estudiante", RolUsuario.Estudiante, Base);
        Db.Usuarios.Add(usuario);
        Db.SaveChanges();
        var primero = new Estudiante("QA-" + Unico(), "[QA] Primero", $"qa-{Unico()}@demo.aulacheck.test", usuario.Id);
        Db.Estudiantes.Add(primero);
        Db.SaveChanges();

        var segundo = new Estudiante("QA-" + Unico(), "[QA] Segundo", $"qa-{Unico()}@demo.aulacheck.test", usuario.Id);
        Db.Estudiantes.Add(segundo);
        Db.SaveChanges(); // No lanza.

        Db.ChangeTracker.Clear();
        var enBase = Db.Estudiantes.AsNoTracking()
            .Where(e => e.Id == primero.Id || e.Id == segundo.Id)
            .ToDictionary(e => e.Id, e => e.UsuarioId);
        Assert.Null(enBase[primero.Id]);          // el primero quedó sin usuario
        Assert.Equal(usuario.Id, enBase[segundo.Id]);
    }

    [Fact]
    public void Estudiantes_UsuarioYaAsociadoAUnEstudianteDemo_SeRechaza()
    {
        var usuarioId = Db.Estudiantes.AsNoTracking().Where(e => e.NumeroCuenta == "DEMO-0001").Select(e => e.UsuarioId).Single();
        Assert.NotNull(usuarioId);

        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Robo de usuario", $"qa-{Unico()}@demo.aulacheck.test", usuarioId));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Estudiantes_UsuarioId");
    }

    [Fact]
    public void Participaciones_ReingresosConDistintaEntrada_SePermiten()
    {
        var sesion = CrearSesionDePrueba();
        var estudianteId = EstudianteId("DEMO-0001");
        Db.Participaciones.AddRange(
            new Participacion(sesion.Id, estudianteId, Base, Base.AddMinutes(20)),
            new Participacion(sesion.Id, estudianteId, Base.AddMinutes(25), Base.AddMinutes(50)),
            new Participacion(sesion.Id, estudianteId, Base.AddMinutes(55)));

        Db.SaveChanges();

        var intervalos = Db.Participaciones.Where(p => p.SesionClaseId == sesion.Id && p.EstudianteId == estudianteId).ToList();
        Assert.Equal(3, intervalos.Count);
        Assert.Single(intervalos, p => p.SalidaUtc == null);
    }

    [Fact]
    public void Participaciones_IntervalosSolapadosConDistintaEntrada_LaBaseLosAcepta()
    {
        // La base solo impide intervalos con la misma entrada; el solapamiento lo debe resolver el motor (Fase 8).
        var sesion = CrearSesionDePrueba();
        var estudianteId = EstudianteId("DEMO-0002");
        Db.Participaciones.AddRange(
            new Participacion(sesion.Id, estudianteId, Base, Base.AddMinutes(40)),
            new Participacion(sesion.Id, estudianteId, Base.AddMinutes(30), Base.AddMinutes(60)));

        Db.SaveChanges();

        Assert.Equal(2, Db.Participaciones.Count(p => p.SesionClaseId == sesion.Id));
    }

    [Fact]
    public void DatosDemo_Demo0002TieneTresIntervalosEnLaSesionFinalizada()
    {
        var sesionId = SesionFinalizadaId();
        var estudianteId = EstudianteId("DEMO-0002");
        var inicio = new DateTime(2026, 11, 9, 14, 0, 0, DateTimeKind.Utc);

        var intervalos = Db.Participaciones.AsNoTracking()
            .Where(p => p.SesionClaseId == sesionId && p.EstudianteId == estudianteId)
            .OrderBy(p => p.EntradaUtc)
            .Select(p => new { p.EntradaUtc, p.SalidaUtc })
            .ToList();

        Assert.Equal(3, intervalos.Count);
        Assert.Equal(
            [(3, 30), (35, 60), (65, 90)],
            intervalos.Select(i => ((int)(i.EntradaUtc - inicio).TotalMinutes, (int)(i.SalidaUtc!.Value - inicio).TotalMinutes)).ToArray());
    }

    [Theory]
    [InlineData("DEMO-0001", 1)]
    [InlineData("DEMO-0002", 3)]
    [InlineData("DEMO-0003", 2)]
    [InlineData("DEMO-0004", 1)]
    [InlineData("DEMO-0005", 1)]
    [InlineData("DEMO-0006", 1)]
    [InlineData("DEMO-0007", 0)]
    [InlineData("DEMO-0008", 2)]
    [InlineData("DEMO-0009", 1)]
    [InlineData("DEMO-0010", 0)]
    public void DatosDemo_IntervalosPorEstudianteEnLaSesionFinalizada(string cuenta, int esperados)
    {
        var sesionId = SesionFinalizadaId();
        var estudianteId = EstudianteId(cuenta);

        Assert.Equal(esperados, Db.Participaciones.Count(p => p.SesionClaseId == sesionId && p.EstudianteId == estudianteId));
    }
}
