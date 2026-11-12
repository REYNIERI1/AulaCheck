using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.UnitTests.Seguridad;

namespace AulaCheck.UnitTests.Dominio;

/// <summary>
/// Fase 4 (parte B), dominio: métodos nuevos de <see cref="Asignatura"/>, <see cref="Estudiante"/> y
/// <see cref="Matricula"/> (actualización atómica, estados y cascada al usuario vinculado).
/// </summary>
public sealed class GestionAcademicaDominioTests
{
    private static readonly DateTime T0 = new(2026, 11, 11, 18, 0, 0, DateTimeKind.Utc);

    private static Asignatura NuevaAsignatura() => new("PM1", "Programación", "A", "2026-III", 1);

    private static Estudiante NuevoEstudiante() => new("C-1", "Uno", "uno@qa.aulacheck.test");

    // ---------- Asignatura ----------

    [Fact]
    public void Asignatura_Nueva_EsActiva_YRecortaLosTextos()
    {
        var a = new Asignatura("  PM1 ", "  Programación  ", " A ", " 2026-III ", 3);

        Assert.Equal(("PM1", "Programación", "A", "2026-III", 3, true, true), (a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.DocenteId, a.Activa, a.AdmiteMatriculas));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Asignatura_Constructor_DocenteNoPositivo_Lanza(int docenteId)
    {
        // Regresión O-B2 (docs/qa/fase-4b-resultados.md): el constructor valida igual que Actualizar.
        var ex = Assert.Throws<ArgumentException>(() => new Asignatura("PM1", "N", "A", "P", docenteId));

        Assert.Equal("docenteId", ex.ParamName);
    }

    [Fact]
    public void Asignatura_Constructor_DocenteUno_EsValido()
        => Assert.Equal(1, new Asignatura("PM1", "N", "A", "P", 1).DocenteId);

    [Fact]
    public void Asignatura_Actualizar_CambiaDatosRecortados_SinTocarElEstado()
    {
        var a = NuevaAsignatura();
        a.Desactivar();

        a.Actualizar(" BD1 ", " Bases ", " B ", " 2027-I ", 2);

        Assert.Equal(("BD1", "Bases", "B", "2027-I", 2, false), (a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.DocenteId, a.Activa));
    }

    [Theory]
    [InlineData("", "N", "A", "P", 1, "codigo")]
    [InlineData("C", " ", "A", "P", 1, "nombre")]
    [InlineData("C", "N", null, "P", 1, "seccion")]
    [InlineData("C", "N", "A", "", 1, "periodo")]
    [InlineData("123456789012345678901", "N", "A", "P", 1, "codigo")]
    [InlineData("C", "N", "12345678901", "P", 1, "seccion")]
    [InlineData("C", "N", "A", "P", 0, "docenteId")]
    [InlineData("C", "N", "A", "P", -3, "docenteId")]
    public void Asignatura_Actualizar_Invalido_LanzaYNoCambiaNada(string? codigo, string? nombre, string? seccion, string? periodo, int docente, string parametro)
    {
        var a = NuevaAsignatura();

        var ex = Assert.Throws<ArgumentException>(() => a.Actualizar(codigo!, nombre!, seccion!, periodo!, docente));

        Assert.Equal(parametro, ex.ParamName);
        Assert.Equal(("PM1", "Programación", "A", "2026-III", 1), (a.Codigo, a.Nombre, a.Seccion, a.Periodo, a.DocenteId));
    }

    [Fact]
    public void Asignatura_Actualizar_LimitesExactos()
    {
        var a = NuevaAsignatura();

        a.Actualizar(new string('c', 20), new string('n', 150), new string('s', 10), new string('p', 20), 1);

        Assert.Equal(150, a.Nombre.Length);
        Assert.Throws<ArgumentException>(() => a.Actualizar("C", new string('n', 151), "A", "P", 1));

        // La longitud del dominio se mide DESPUÉS de recortar (la API la mide antes: contrato).
        a.Actualizar("  " + new string('c', 20) + "  ", "N", "A", "P", 1);
        Assert.Equal(20, a.Codigo.Length);
    }

    [Fact]
    public void Asignatura_Estados_SonIdempotentes()
    {
        var a = NuevaAsignatura();

        a.CambiarEstado(false);
        a.CambiarEstado(false);
        Assert.False(a.Activa);
        Assert.False(a.AdmiteMatriculas);

        a.Activar();
        a.Activar();
        Assert.True(a.Activa);

        a.Desactivar();
        Assert.False(a.Activa);

        a.CambiarEstado(true);
        Assert.True(a.AdmiteMatriculas);
    }

    // ---------- Estudiante ----------

    [Fact]
    public void Estudiante_Nuevo_EsActivo_RecortaYCorreoEnMinusculas()
    {
        var e = new Estudiante("  C-1 ", "  Uno  ", "  UNO@QA.AulaCheck.TEST ");

        Assert.Equal(("C-1", "Uno", "uno@qa.aulacheck.test", true, (int?)null, true), (e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional, e.Activo, e.UsuarioId, e.AdmiteMatriculas));
    }

    [Fact]
    public void Estudiante_ActualizarDatos_NormalizaSinTocarEstadoNiUsuario()
    {
        var u = UsuariosDePrueba.Crear(5, "e@qa.aulacheck.test", "x", RolUsuario.Estudiante);
        var e = new Estudiante("C-1", "Uno", "uno@qa.aulacheck.test", u);
        e.CambiarEstado(false);

        e.ActualizarDatos(" C-2 ", " Dos ", " DOS@qa.AULACHECK.test ");

        Assert.Equal(("C-2", "Dos", "dos@qa.aulacheck.test", false, (int?)5), (e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional, e.Activo, e.UsuarioId));
        Assert.Same(u, e.Usuario);
    }

    [Theory]
    [InlineData("", "N", "a@b", "numeroCuenta")]
    [InlineData("C", "", "a@b", "nombreCompleto")]
    [InlineData("C", "N", "", "emailInstitucional")]
    [InlineData("C", "N", "sin-arroba", "emailInstitucional")]
    [InlineData("C", "N", "@b", "emailInstitucional")]
    [InlineData("C", "N", "a@", "emailInstitucional")]
    [InlineData("123456789012345678901", "N", "a@b", "numeroCuenta")]
    public void Estudiante_ActualizarDatos_Invalido_LanzaYNoCambiaNada(string cuenta, string nombre, string email, string parametro)
    {
        var e = NuevoEstudiante();

        var ex = Assert.Throws<ArgumentException>(() => e.ActualizarDatos(cuenta, nombre, email));

        Assert.Equal(parametro, ex.ParamName);
        Assert.Equal(("C-1", "Uno", "uno@qa.aulacheck.test"), (e.NumeroCuenta, e.NombreCompleto, e.EmailInstitucional));
    }

    [Fact]
    public void Estudiante_ActualizarDatos_CorreoDe257_Lanza()
    {
        var email = new string('a', 257 - "@qa.test".Length) + "@qa.test";

        Assert.Throws<ArgumentException>(() => NuevoEstudiante().ActualizarDatos("C", "N", email));
    }

    [Fact]
    public void Estudiante_CambiarEstado_SinUsuario_SoloElEstudiante()
    {
        var e = NuevoEstudiante();

        e.CambiarEstado(false);
        Assert.False(e.Activo);
        Assert.False(e.AdmiteMatriculas);

        e.CambiarEstado(true);
        Assert.True(e.Activo);
    }

    [Fact]
    public void Estudiante_CambiarEstado_ConUsuarioCargado_ArrastraAlUsuario_SinRotarElSello()
    {
        var u = UsuariosDePrueba.Crear(5, "e@qa.aulacheck.test", "x", RolUsuario.Estudiante);
        var e = new Estudiante("C-1", "Uno", "uno@qa.aulacheck.test", u);
        var sello = u.SelloSeguridad;

        e.CambiarEstado(false);
        Assert.False(u.Activo);
        e.CambiarEstado(false); // idempotente
        Assert.False(u.Activo);

        e.CambiarEstado(true);
        Assert.True(e.Activo);
        Assert.True(u.Activo);
        Assert.Equal(sello, u.SelloSeguridad);
    }

    [Fact]
    public void Estudiante_CambiarEstado_ConUsuarioIdSinNavegacion_Lanza_YNoCambia()
    {
        var e = new Estudiante("C-1", "Uno", "uno@qa.aulacheck.test", usuarioId: 9);

        Assert.Throws<InvalidOperationException>(() => e.CambiarEstado(false));
        Assert.True(e.Activo);
    }

    [Fact]
    public void Estudiante_ActivarYDesactivar_NoTocanAlUsuario()
    {
        // Solo CambiarEstado arrastra al usuario. Activar/Desactivar (anteriores a la Fase 4) no lo hacen.
        var u = UsuariosDePrueba.Crear(5, "e@qa.aulacheck.test", "x", RolUsuario.Estudiante);
        var e = new Estudiante("C-1", "Uno", "uno@qa.aulacheck.test", u);

        e.Desactivar();

        Assert.False(e.Activo);
        Assert.True(u.Activo);
    }

    [Fact]
    public void Estudiante_ConUsuarioDeOtroRol_Lanza()
    {
        var docente = UsuariosDePrueba.Crear(5, "d@qa.aulacheck.test", "x", RolUsuario.Docente);

        Assert.Throws<InvalidOperationException>(() => new Estudiante("C-1", "Uno", "uno@qa.aulacheck.test", docente));
    }

    // ---------- Matricula ----------

    [Fact]
    public void Matricula_Nueva_EsActiva()
    {
        var m = new Matricula(1, 2, T0);

        Assert.Equal((1, 2, EstadoMatricula.Activa, T0), (m.AsignaturaId, m.EstudianteId, m.Estado, m.FechaMatriculaUtc));
    }

    [Fact]
    public void Matricula_CambiarEstado_RetirarYReactivar_Idempotente_ConservaLaFecha()
    {
        var m = new Matricula(1, 2, T0);

        m.CambiarEstado(EstadoMatricula.Retirada);
        m.CambiarEstado(EstadoMatricula.Retirada);
        Assert.Equal(EstadoMatricula.Retirada, m.Estado);

        m.CambiarEstado(EstadoMatricula.Activa);
        Assert.Equal(EstadoMatricula.Activa, m.Estado);
        Assert.Equal(T0, m.FechaMatriculaUtc);

        m.Retirar();
        Assert.Equal(EstadoMatricula.Retirada, m.Estado);
        m.Reactivar();
        Assert.Equal(EstadoMatricula.Activa, m.Estado);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(-1)]
    public void Matricula_CambiarEstado_NoDefinido_Lanza_YNoCambia(int valor)
    {
        var m = new Matricula(1, 2, T0);

        var ex = Assert.Throws<ArgumentException>(() => m.CambiarEstado((EstadoMatricula)valor));

        Assert.Equal("estado", ex.ParamName);
        Assert.Equal(EstadoMatricula.Activa, m.Estado);
    }

    [Fact]
    public void Usuario_ActivarDesactivar_SiguenSinRotarElSello()
    {
        var u = new Usuario("x@qa.aulacheck.test", "h", "[QA] x", RolUsuario.Estudiante, T0);
        var sello = u.SelloSeguridad;

        u.Desactivar();
        u.Activar();

        Assert.Equal(sello, u.SelloSeguridad);
    }
}
