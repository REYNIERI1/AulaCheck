using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// Fase 4 (parte B): repositorios EF Core de la gestión académica y <c>UnidadDeTrabajo</c> contra AulaCheckDB, más
/// la regresión O-3 del <c>SesionesRepository</c>. Todo dentro de la transacción de la prueba (rollback al terminar)
/// y SOLO con filas [QA] creadas dentro de ella: los datos demo se leen, nunca se modifican.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class GestionAcademicaRepositoriosTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    private static readonly System.Reflection.Assembly Infra = typeof(AulaCheckDbContext).Assembly;

    private T Repo<T>(string nombre)
        => (T)Activator.CreateInstance(Infra.GetType("AulaCheck.Infrastructure.Repositories." + nombre, throwOnError: true)!, Db)!;

    private IAsignaturasRepository Asignaturas() => Repo<IAsignaturasRepository>("AsignaturasRepository");

    private IEstudiantesRepository Estudiantes() => Repo<IEstudiantesRepository>("EstudiantesRepository");

    private IMatriculasRepository Matriculas() => Repo<IMatriculasRepository>("MatriculasRepository");

    private IUnidadDeTrabajo Unidad() => Repo<IUnidadDeTrabajo>("UnidadDeTrabajo");

    private int DocenteDemo() => Db.Docentes.AsNoTracking().OrderBy(d => d.Id).Select(d => d.Id).First();

    private Asignatura NuevaAsignatura(string? codigo = null, string? nombre = null)
    {
        var a = new Asignatura(codigo ?? "QA-" + Unico(), nombre ?? "[QA] Repo", "QA", "2026-III", DocenteDemo());
        Db.Asignaturas.Add(a);
        Db.SaveChanges();
        return a;
    }

    private Estudiante NuevoEstudiante(string? nombre = null)
    {
        var u = Unico();
        var e = new Estudiante("QA-" + u, nombre ?? "[QA] Repo " + u, $"qa-{u}@qa.aulacheck.test");
        Db.Estudiantes.Add(e);
        Db.SaveChanges();
        return e;
    }

    // ---------- Búsqueda con comodines literales ----------

    [Theory]
    [InlineData("5%", "5x")]
    [InlineData("a_b", "acb")]
    [InlineData("[z]", "z")]
    [InlineData("c:\\x", "c:x")]
    public async Task Listar_ComodinesComoLiterales(string literal, string trampa)
    {
        var marca = Unico();
        var buena = NuevoEstudiante($"[QA] {marca} {literal}");
        NuevoEstudiante($"[QA] {marca} {trampa}");
        var asignatura = NuevaAsignatura(nombre: $"[QA] {marca} {literal}");
        NuevaAsignatura(nombre: $"[QA] {marca} {trampa}");

        var estudiantes = await Estudiantes().ListarAsync(new FiltroEstudiantes(1, 100, $"{marca} {literal}", null));
        var asignaturas = await Asignaturas().ListarAsync(new FiltroAsignaturas(1, 100, $"{marca} {literal}", null, null, null));

        Assert.Equal(buena.Id, Assert.Single(estudiantes.Items).Id);
        Assert.Equal(asignatura.Id, Assert.Single(asignaturas.Items).Id);
        Assert.Equal(1, estudiantes.Total);
    }

    [Fact]
    public async Task Listar_SinDistinguirMayusculas_YPaginaFueraDeRango()
    {
        var marca = Unico();
        for (var i = 0; i < 3; i++)
        {
            NuevoEstudiante($"[QA] {marca} n{i}");
        }

        var todos = await Estudiantes().ListarAsync(new FiltroEstudiantes(1, 2, marca.ToUpperInvariant(), null));
        var fuera = await Estudiantes().ListarAsync(new FiltroEstudiantes(3, 2, marca, null));
        var enorme = await Estudiantes().ListarAsync(new FiltroEstudiantes(int.MaxValue, 100, marca, null));

        Assert.Equal(3, todos.Total);
        Assert.Equal(2, todos.Items.Count);
        Assert.Empty(fuera.Items);
        Assert.Equal(3, fuera.Total);
        Assert.Empty(enorme.Items);
    }

    [Fact]
    public async Task Listar_Docente_SoloSusAsignaturas_ConDocenteYMatriculasActivas()
    {
        var docente = DocenteDemo();
        var pagina = await Asignaturas().ListarAsync(new FiltroAsignaturas(1, 100, null, null, null, docente));

        Assert.NotEmpty(pagina.Items);
        Assert.All(pagina.Items, a => Assert.Equal(docente, a.Docente.Id));
        foreach (var a in pagina.Items)
        {
            Assert.Equal(Db.Matriculas.Count(m => m.AsignaturaId == a.Id && m.Estado == EstadoMatricula.Activa), a.EstudiantesMatriculados);
            Assert.StartsWith("[DEMO]", a.Docente.NombreCompleto, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ConsultasDocentes_NoExponenHashNiSello_YOrdenPorNombre()
    {
        var docentes = await Repo<IConsultasDocentes>("ConsultasDocentes").ListarAsync();

        Assert.Equal(Db.Docentes.Count(), docentes.Count);
        Assert.Equal(docentes.Select(d => d.NombreCompleto).Order(StringComparer.CurrentCultureIgnoreCase), docentes.Select(d => d.NombreCompleto));
        Assert.DoesNotContain(typeof(DocenteDetalle).GetProperties(), p => p.Name.Contains("Hash", StringComparison.Ordinal) || p.Name.Contains("Sello", StringComparison.Ordinal));
    }

    // ---------- Dependencias ----------

    [Fact]
    public async Task Dependencias_DeFilasQaCreadasEnLaTransaccion()
    {
        var a = NuevaAsignatura();
        var e = NuevoEstudiante();

        Assert.False((await Asignaturas().ObtenerDependenciasAsync(a.Id)).Alguna);
        Assert.False((await Estudiantes().ObtenerDependenciasAsync(e.Id)).Alguna);

        Db.Matriculas.Add(new Matricula(a.Id, e.Id, Base));
        Db.SaveChanges();

        Assert.Equal(new DependenciasAsignatura(true, false, false), await Asignaturas().ObtenerDependenciasAsync(a.Id));
        Assert.Equal(new DependenciasEstudiante(true, false, false, false, false, false), await Estudiantes().ObtenerDependenciasAsync(e.Id));
        Assert.Equal(new DependenciasAsignatura(false, false, false), await Asignaturas().ObtenerDependenciasAsync(int.MaxValue));
    }

    // ---------- Unidad de trabajo: traducción de errores ----------

    [Fact]
    public async Task UnidadDeTrabajo_Duplicado_YLimpiaElRastreador()
    {
        var a = NuevaAsignatura();
        var e = NuevoEstudiante();
        Db.ChangeTracker.Clear();

        Db.Asignaturas.Add(new Asignatura(a.Codigo, "[QA] Dup", a.Seccion, a.Periodo, a.DocenteId));
        Assert.Equal(ResultadoGuardado.Duplicado, await Unidad().GuardarCambiosAsync());
        Assert.Empty(Db.ChangeTracker.Entries());

        Db.Estudiantes.Add(new Estudiante(e.NumeroCuenta, "[QA] Dup", "qa-otro-" + Unico() + "@qa.aulacheck.test"));
        Assert.Equal(ResultadoGuardado.Duplicado, await Unidad().GuardarCambiosAsync());

        Db.Estudiantes.Add(new Estudiante("QA-" + Unico(), "[QA] Dup", e.EmailInstitucional.ToUpperInvariant()));
        Assert.Equal(ResultadoGuardado.Duplicado, await Unidad().GuardarCambiosAsync());

        Db.Matriculas.Add(new Matricula(a.Id, e.Id, Base));
        Assert.Equal(ResultadoGuardado.Guardado, await Unidad().GuardarCambiosAsync());
        Db.ChangeTracker.Clear();
        Db.Matriculas.Add(new Matricula(a.Id, e.Id, Base));
        Assert.Equal(ResultadoGuardado.Duplicado, await Unidad().GuardarCambiosAsync());
    }

    [Fact]
    public async Task UnidadDeTrabajo_ReferenciaInvalida_PorFk()
    {
        var a = NuevaAsignatura();
        var e = NuevoEstudiante();
        Db.Matriculas.Add(new Matricula(a.Id, e.Id, Base));
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        Db.Asignaturas.Add(new Asignatura("QA-" + Unico(), "[QA] FK", "QA", "2026-III", int.MaxValue));
        Assert.Equal(ResultadoGuardado.ReferenciaInvalida, await Unidad().GuardarCambiosAsync());

        // Borrar una asignatura [QA] con matrículas: la FK NO ACTION lo impide.
        var cargada = await Asignaturas().ObtenerAsync(a.Id);
        Asignaturas().Eliminar(cargada!);
        Assert.Equal(ResultadoGuardado.ReferenciaInvalida, await Unidad().GuardarCambiosAsync());
        Assert.Equal(1, Db.Asignaturas.Count(x => x.Id == a.Id));
    }

    [Fact]
    public async Task UnidadDeTrabajo_RegistroInexistente_SiOtraPeticionLoBorro()
    {
        var a = NuevaAsignatura();
        Db.ChangeTracker.Clear();
        var cargada = await Asignaturas().ObtenerAsync(a.Id);
        Db.Database.ExecuteSql($"DELETE FROM academico.Asignaturas WHERE Id = {a.Id}");

        cargada!.CambiarEstado(false);
        Assert.Equal(ResultadoGuardado.RegistroInexistente, await Unidad().GuardarCambiosAsync());
    }

    [Fact]
    public async Task Estudiante_CambiarEstadoConUsuario_UnSoloGuardadoActualizaAmbos()
    {
        var u = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Vinculado", RolUsuario.Estudiante, Base);
        Db.Usuarios.Add(u);
        Db.SaveChanges();
        var e = new Estudiante("QA-" + Unico(), "[QA] Vinculado", $"qa-{Unico()}@qa.aulacheck.test", u);
        Db.Estudiantes.Add(e);
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var cargado = await Estudiantes().ObtenerConUsuarioAsync(e.Id);
        Assert.NotNull(cargado!.Usuario);
        cargado.CambiarEstado(false);
        Assert.Equal(ResultadoGuardado.Guardado, await Unidad().GuardarCambiosAsync());

        Assert.False(Db.Estudiantes.AsNoTracking().Single(x => x.Id == e.Id).Activo);
        Assert.False(Db.Usuarios.AsNoTracking().Single(x => x.Id == u.Id).Activo);
        Assert.Equal(new DependenciasEstudiante(false, false, false, false, false, true), await Estudiantes().ObtenerDependenciasAsync(e.Id));
    }

    // ---------- Regresión O-3 y D-05 en el repositorio de sesiones ----------

    private ISesionesRepository Sesiones() => Repo<ISesionesRepository>("SesionesRepository");

    [Fact]
    public async Task O3_JtiRevocadoConEspacios_SeGuardaRecortado_YSeReconoceConOSinEspacios()
    {
        var u = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Temporal", RolUsuario.Estudiante, Base);
        Db.Usuarios.Add(u);
        Db.SaveChanges();
        var jti = "qa-o3-" + Unico();

        await Sesiones().RevocarAsync(new TokenRevocado("  " + jti + " ", u.Id, Base.AddHours(1), Base), Base.AddSeconds(-30));

        Assert.Equal(jti, Db.TokensRevocados.AsNoTracking().Single(t => t.UsuarioId == u.Id).Jti);
        Assert.True(await Sesiones().EstaRevocadoAsync(jti));
        Assert.True(await Sesiones().EstaRevocadoAsync("  " + jti + "  "));
        Assert.True(await Sesiones().EstaRevocadoAsync("\t" + jti));
        Assert.False(await Sesiones().EstaRevocadoAsync(jti + "x"));
    }

    [Fact]
    public async Task D05_RevocarUnJtiYaExistente_NoLanza_NiDuplica()
    {
        var u = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Temporal", RolUsuario.Estudiante, Base);
        Db.Usuarios.Add(u);
        Db.SaveChanges();
        var jti = "qa-d05-" + Unico();

        for (var i = 0; i < 3; i++)
        {
            await Sesiones().RevocarAsync(new TokenRevocado(jti, u.Id, Base.AddHours(1), Base.AddSeconds(i)), Base.AddSeconds(-30));
        }

        var fila = Assert.Single(Db.TokensRevocados.AsNoTracking().Where(t => t.Jti == jti).ToList());
        Assert.Equal(Base, fila.RevocadoEnUtc); // la primera revocación prevalece
    }
}
