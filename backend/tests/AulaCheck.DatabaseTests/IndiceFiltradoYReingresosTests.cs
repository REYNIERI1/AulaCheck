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
        // Fase 5: los 5 estudiantes importados de 2026-III (si la base está sincronizada) tampoco tienen usuario.
        var importados = DatosCanvasImportados.Detectar(Db) == EstadoDatosDemo.Sembrado ? 0 : DatosCanvasImportados.CuentasImportadas.Length;
        Assert.Equal(2 + importados, Db.Estudiantes.Count(e => e.UsuarioId == null));

        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Sin usuario A", $"qa-{Unico()}@demo.aulacheck.test"));
        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Sin usuario B", $"qa-{Unico()}@demo.aulacheck.test"));

        Db.SaveChanges();

        // Los 2 demo sin usuario (DEMO-0009, DEMO-0010) + los importados + los 2 nuevos: el índice filtrado admite varios NULL.
        Assert.Equal(4 + importados, Db.Estudiantes.Count(e => e.UsuarioId == null));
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
    /// REGRESIÓN D-01 (Fase 2 → corregido en Fase 3). Antes, con el usuario y su estudiante rastreados en el mismo
    /// DbContext, EF "corregía" el grafo 1:1 poniendo en NULL el UsuarioId del primer estudiante. Ahora la relación es
    /// N:1 con índice único: el segundo estudiante llega a la base, que lo rechaza (2601), y el primero conserva su cuenta.
    /// </summary>
    [Fact]
    public void Regresion_D01_DosEstudiantesRastreadosConElMismoUsuario_SeRechazaYElPrimeroConservaSuUsuario()
    {
        var usuario = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Estudiante", RolUsuario.Estudiante, Base);
        Db.Usuarios.Add(usuario);
        Db.SaveChanges();
        var primero = new Estudiante("QA-" + Unico(), "[QA] Primero", $"qa-{Unico()}@qa.aulacheck.test", usuario.Id);
        Db.Estudiantes.Add(primero);
        Db.SaveChanges();

        // Sin limpiar el rastreador: ambos estudiantes y el usuario siguen rastreados.
        var segundo = new Estudiante("QA-" + Unico(), "[QA] Segundo", $"qa-{Unico()}@qa.aulacheck.test", usuario.Id);
        Db.Estudiantes.Add(segundo);

        var sql = SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Estudiantes_UsuarioId");
        Assert.Equal(2601, sql.Number);

        // En memoria y en la base, el primero conserva su UsuarioId.
        Assert.Equal(usuario.Id, primero.UsuarioId);
        Db.ChangeTracker.Clear();
        Assert.Equal(usuario.Id, Db.Estudiantes.AsNoTracking().Where(e => e.Id == primero.Id).Select(e => e.UsuarioId).Single());
        Assert.Equal(1, Db.Estudiantes.Count(e => e.UsuarioId == usuario.Id));
    }

    /// <summary>REGRESIÓN D-01, variante Docente (antes también era 1:1 con Usuario).</summary>
    [Fact]
    public void Regresion_D01_DosDocentesRastreadosConElMismoUsuario_SeRechazaYElPrimeroConservaSuUsuario()
    {
        var usuario = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Docente", RolUsuario.Docente, Base);
        Db.Usuarios.Add(usuario);
        Db.SaveChanges();
        var primero = new Docente(usuario, "QA-" + Unico());
        Db.Docentes.Add(primero);
        Db.SaveChanges();

        var segundo = new Docente(usuario, "QA-" + Unico());
        Db.Docentes.Add(segundo);

        var sql = SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Docentes_UsuarioId");
        Assert.Equal(2601, sql.Number);

        Assert.Equal(usuario.Id, primero.UsuarioId);
        Db.ChangeTracker.Clear();
        Assert.Equal(usuario.Id, Db.Docentes.AsNoTracking().Where(d => d.Id == primero.Id).Select(d => d.UsuarioId).Single());
        Assert.Equal(1, Db.Docentes.Count(d => d.UsuarioId == usuario.Id));
    }

    /// <summary>REGRESIÓN D-01 con objetos sin guardar: dos estudiantes nuevos que apuntan al mismo Usuario nuevo.</summary>
    [Fact]
    public void Regresion_D01_DosEstudiantesNuevosConElMismoUsuarioNuevo_SeRechaza()
    {
        var usuario = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Estudiante", RolUsuario.Estudiante, Base);
        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] A", $"qa-{Unico()}@qa.aulacheck.test", usuario));
        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] B", $"qa-{Unico()}@qa.aulacheck.test", usuario));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_Estudiantes_UsuarioId");
    }

    /// <summary>REGRESIÓN D-01 (dominio): las sobrecargas con <see cref="Usuario"/> validan el rol.</summary>
    [Theory]
    [InlineData(RolUsuario.Estudiante)]
    [InlineData(RolUsuario.Administrador)]
    public void Regresion_D01_DocenteConUsuarioDeOtroRol_SeRechazaEnElDominio(RolUsuario rol)
    {
        var usuario = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Otro rol", rol, Base);

        Assert.Throws<InvalidOperationException>(() => new Docente(usuario, "QA-" + Unico()));
    }

    [Theory]
    [InlineData(RolUsuario.Docente)]
    [InlineData(RolUsuario.Administrador)]
    public void Regresion_D01_EstudianteConUsuarioDeOtroRol_SeRechazaEnElDominio(RolUsuario rol)
    {
        var usuario = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Otro rol", rol, Base);

        Assert.Throws<InvalidOperationException>(() => new Estudiante("QA-" + Unico(), "[QA] E", $"qa-{Unico()}@qa.aulacheck.test", usuario));
        var estudiante = new Estudiante("QA-" + Unico(), "[QA] E", $"qa-{Unico()}@qa.aulacheck.test");
        Assert.Throws<InvalidOperationException>(() => estudiante.AsociarUsuario(usuario));
        Assert.Null(estudiante.UsuarioId);
        Assert.Null(estudiante.Usuario);
    }

    [Fact]
    public void Regresion_D01_SobrecargasConElRolCorrecto_SeAceptan()
    {
        var uDocente = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] D", RolUsuario.Docente, Base);
        var uEstudiante = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] E", RolUsuario.Estudiante, Base);

        var docente = new Docente(uDocente, "QA-" + Unico());
        var estudiante = new Estudiante("QA-" + Unico(), "[QA] E", $"qa-{Unico()}@qa.aulacheck.test", uEstudiante);

        Assert.Same(uDocente, docente.Usuario);
        Assert.Same(uEstudiante, estudiante.Usuario);
    }

    [Fact]
    public void Regresion_D01_EstudianteConOtroUsuarioAsociado_NoSeReasocia()
    {
        var estudiante = new Estudiante("QA-" + Unico(), "[QA] E", $"qa-{Unico()}@qa.aulacheck.test", usuarioId: 1000);

        Assert.Throws<InvalidOperationException>(() => estudiante.AsociarUsuario(2000));
        Assert.Equal(1000, estudiante.UsuarioId);
    }

    [Fact]
    public void Regresion_D01_IndicesUnicosDeUsuarioIdExisten()
    {
        var indices = Db.Database.SqlQueryRaw<string>(
                "SELECT i.name + ':' + CAST(i.is_unique AS varchar(1)) + ':' + CAST(i.has_filter AS varchar(1)) AS [Value] " +
                "FROM sys.indexes i WHERE i.name IN ('UX_Docentes_UsuarioId', 'UX_Estudiantes_UsuarioId')")
            .AsEnumerable().Order(StringComparer.Ordinal).ToList();

        Assert.Equal(["UX_Docentes_UsuarioId:1:0", "UX_Estudiantes_UsuarioId:1:1"], indices);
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
