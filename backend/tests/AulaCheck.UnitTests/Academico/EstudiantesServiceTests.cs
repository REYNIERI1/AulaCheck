using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.UnitTests.Seguridad;

namespace AulaCheck.UnitTests.Academico;

/// <summary>
/// <see cref="EstudiantesService"/> (Fase 4, parte B): resultados, duplicados de número de cuenta y correo, y la
/// desactivación en cascada del usuario vinculado en un ÚNICO guardado.
/// </summary>
public sealed class EstudiantesServiceTests
{
    private readonly EntornoAcademico _e = new();

    private static DatosEstudiante Datos(string cuenta = "C-NUEVO", string nombre = "Nuevo", string email = "nuevo@qa.aulacheck.test")
        => new(cuenta, nombre, email);

    private Usuario UsuarioEstudiante(int id, bool activo = true)
        => UsuariosDePrueba.Crear(id, $"u{id}@qa.aulacheck.test", "x", RolUsuario.Estudiante, activo);

    // ---------- Listar / Obtener ----------

    [Fact]
    public async Task Listar_NormalizaLaBusqueda_YPasaElFiltroDeEstado()
    {
        _e.Alumno("C-1");
        _e.Alumno("C-2", activo: false);

        var pagina = await _e.Estudiantes().ListarAsync(new ConsultaEstudiantes(1, 20, "  c-  ", false));

        Assert.Equal(new FiltroEstudiantes(1, 20, "c-", false), _e.Almacen.UltimoFiltroEstudiantes);
        Assert.Equal("C-2", Assert.Single(pagina.Items).NumeroCuenta);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Listar_BusquedaVacia_SinFiltro(string? buscar)
    {
        _e.Alumno("C-1");

        await _e.Estudiantes().ListarAsync(new ConsultaEstudiantes(1, 20, buscar, null));

        Assert.Null(_e.Almacen.UltimoFiltroEstudiantes!.Buscar);
    }

    [Fact]
    public async Task Listar_ComodinesLiterales_LleganSinEscaparAlRepositorio()
    {
        await _e.Estudiantes().ListarAsync(new ConsultaEstudiantes(1, 20, " 100%_[a] ", null));

        Assert.Equal("100%_[a]", _e.Almacen.UltimoFiltroEstudiantes!.Buscar);
    }

    [Fact]
    public async Task Listar_ConsultaNula_Lanza()
        => await Assert.ThrowsAsync<ArgumentNullException>(() => _e.Estudiantes().ListarAsync(null!));

    [Fact]
    public async Task Obtener_Ok_YInexistente_NoEncontrado()
    {
        var a = _e.Alumno("C-1");

        var ok = await _e.Estudiantes().ObtenerAsync(a.Id);
        var no = await _e.Estudiantes().ObtenerAsync(999_999);
        var cero = await _e.Estudiantes().ObtenerAsync(0);

        Assert.Equal(TipoResultado.Ok, ok.Tipo);
        Assert.Equal(new EstudianteDetalle(a.Id, "C-1", "Estudiante C-1", "c-1@qa.aulacheck.test", true, null), ok.Valor);
        Assert.Equal(TipoResultado.NoEncontrado, no.Tipo);
        Assert.Equal(EstudiantesService.MensajeNoEncontrado, no.Detalle);
        Assert.Equal(TipoResultado.NoEncontrado, cero.Tipo);
    }

    // ---------- Crear ----------

    [Fact]
    public async Task Crear_Creado_RecortaYCorreoEnMinusculas_ActivoSinUsuario()
    {
        var r = await _e.Estudiantes().CrearAsync(Datos("  C-9 ", "  Nombre Apellido ", "  Mixto.CASE@QA.AulaCheck.Test  "));

        Assert.Equal(TipoResultado.Creado, r.Tipo);
        var v = r.Valor!;
        Assert.Equal(("C-9", "Nombre Apellido", "mixto.case@qa.aulacheck.test", true, (int?)null), (v.NumeroCuenta, v.NombreCompleto, v.EmailInstitucional, v.Activo, v.UsuarioId));
        Assert.Contains(_e.LogEstudiantes.Entradas, l => l.Evento.Id == 2101);
    }

    [Theory]
    [InlineData("", "N", "a@b", "NumeroCuenta")]
    [InlineData("123456789012345678901", "N", "a@b", "NumeroCuenta")]
    [InlineData("C", "", "a@b", "NombreCompleto")]
    [InlineData("C", "N", "", "EmailInstitucional")]
    [InlineData("C", "N", "sin-arroba", "EmailInstitucional")]
    [InlineData("C", "N", "@inicio", "EmailInstitucional")]
    [InlineData("C", "N", "final@", "EmailInstitucional")]
    public async Task Crear_DatoInvalido_Validacion(string cuenta, string nombre, string email, string clave)
    {
        var r = await _e.Estudiantes().CrearAsync(Datos(cuenta, nombre, email));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.Equal(clave, Assert.Single(r.Errores).Key);
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Crear_NumeroCuentaDuplicado_Conflicto()
    {
        _e.Alumno("C-1");

        var r = await _e.Estudiantes().CrearAsync(Datos("C-1", email: "otro@qa.aulacheck.test"));

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal("Ya existe un estudiante con el número de cuenta 'C-1'.", r.Detalle);
    }

    [Fact]
    public async Task Crear_CorreoDuplicado_ConOtraGrafia_Conflicto()
    {
        _e.Alumno("C-1", email: "uno@qa.aulacheck.test");

        var r = await _e.Estudiantes().CrearAsync(Datos("C-2", email: " UNO@QA.AULACHECK.TEST "));

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal("Ya existe un estudiante con el correo institucional 'uno@qa.aulacheck.test'.", r.Detalle);
    }

    [Fact]
    public async Task Crear_AmbosDuplicados_InformaPrimeroElNumeroDeCuenta()
    {
        _e.Alumno("C-1", email: "uno@qa.aulacheck.test");

        var r = await _e.Estudiantes().CrearAsync(Datos("C-1", email: "uno@qa.aulacheck.test"));

        Assert.Contains("número de cuenta", r.Detalle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Crear_CarreraAlGuardar_Conflicto_ConElMotivoConcreto()
    {
        // La otra petición "simultánea" inserta el mismo número de cuenta justo antes del guardado.
        _e.Almacen.AntesDeGuardar = alm =>
        {
            alm.AntesDeGuardar = null;
            alm.AgregarEstudiante("C-RACE", "Otro", "otro-race@qa.aulacheck.test");
        };

        var r = await _e.Estudiantes().CrearAsync(Datos("C-RACE"));

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal("Ya existe un estudiante con el número de cuenta 'C-RACE'.", r.Detalle);
        Assert.Single(_e.Almacen.Estudiantes.Values, x => x.NumeroCuenta == "C-RACE");
    }

    [Fact]
    public async Task Crear_CarreraAlGuardarSinDuplicadoVisible_ConflictoGenerico()
    {
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.Duplicado);

        var r = await _e.Estudiantes().CrearAsync(Datos());

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal("Ya existe un estudiante con ese número de cuenta o correo institucional.", r.Detalle);
    }

    [Fact]
    public async Task Crear_DatosNulos_Lanza()
        => await Assert.ThrowsAsync<ArgumentNullException>(() => _e.Estudiantes().CrearAsync(null!));

    // ---------- Actualizar ----------

    [Fact]
    public async Task Actualizar_Ok_NoCambiaEstadoNiUsuario()
    {
        var u = UsuarioEstudiante(40, activo: false);
        var a = _e.Almacen.AgregarEstudiante("C-1", "Uno", "uno@qa.aulacheck.test", activo: false, usuario: u);

        var r = await _e.Estudiantes().ActualizarAsync(a.Id, Datos(" C-1B ", " Uno B ", " UnoB@QA.aulacheck.test "));

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Equal(new EstudianteDetalle(a.Id, "C-1B", "Uno B", "unob@qa.aulacheck.test", false, 40), r.Valor);
        Assert.False(u.Activo);
        Assert.Contains(_e.LogEstudiantes.Entradas, l => l.Evento.Id == 2102);
    }

    [Fact]
    public async Task Actualizar_ConSusMismosDatos_Ok()
    {
        var a = _e.Alumno("C-1");

        Assert.Equal(TipoResultado.Ok, (await _e.Estudiantes().ActualizarAsync(a.Id, Datos("C-1", "Otro", "c-1@qa.aulacheck.test"))).Tipo);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999_999)]
    public async Task Actualizar_Inexistente_NoEncontrado(int id)
        => Assert.Equal(TipoResultado.NoEncontrado, (await _e.Estudiantes().ActualizarAsync(id, Datos())).Tipo);

    [Fact]
    public async Task Actualizar_Invalido_Validacion_YNoGuarda()
    {
        var a = _e.Alumno("C-1");

        var r = await _e.Estudiantes().ActualizarAsync(a.Id, Datos("C-1", "N", "sin-arroba"));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.Equal(0, _e.Almacen.Guardados);
        Assert.Equal("c-1@qa.aulacheck.test", _e.Almacen.Estudiantes[a.Id].EmailInstitucional);
    }

    [Theory]
    [InlineData("C-2", "nuevo@qa.aulacheck.test", "número de cuenta")]
    [InlineData("C-9", "c-2@qa.aulacheck.test", "correo institucional")]
    public async Task Actualizar_QueCreaUnDuplicado_Conflicto_YNoGuarda(string cuenta, string email, string motivo)
    {
        var a = _e.Alumno("C-1");
        _e.Alumno("C-2");

        var r = await _e.Estudiantes().ActualizarAsync(a.Id, Datos(cuenta, "X", email));

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Contains(motivo, r.Detalle, StringComparison.Ordinal);
        Assert.Equal("C-1", _e.Almacen.Estudiantes[a.Id].NumeroCuenta);
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Actualizar_CarreraFilaBorrada_NoEncontrado()
    {
        var a = _e.Alumno("C-1");
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.RegistroInexistente);

        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Estudiantes().ActualizarAsync(a.Id, Datos())).Tipo);
    }

    // ---------- Cambiar estado (y usuario vinculado) ----------

    [Fact]
    public async Task CambiarEstado_SinUsuario_SoloElEstudiante()
    {
        var a = _e.Alumno("C-1");

        var r = await _e.Estudiantes().CambiarEstadoAsync(a.Id, false);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.False(r.Valor!.Activo);
        Assert.Null(r.Valor.UsuarioId);
        Assert.False(_e.Almacen.Estudiantes[a.Id].Activo);
    }

    [Fact]
    public async Task CambiarEstado_Desactivar_ConUsuario_DesactivaAmbosEnUnSoloGuardado()
    {
        var u = UsuarioEstudiante(41);
        var a = _e.Almacen.AgregarEstudiante("C-1", "Uno", "uno@qa.aulacheck.test", usuario: u);
        var sello = u.SelloSeguridad;

        var r = await _e.Estudiantes().CambiarEstadoAsync(a.Id, false);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.False(r.Valor!.Activo);
        Assert.Equal(41, r.Valor.UsuarioId);
        Assert.False(_e.Almacen.Estudiantes[a.Id].Activo);
        Assert.False(u.Activo);
        Assert.Equal(1, _e.Almacen.Guardados);       // misma transacción
        Assert.Equal(sello, u.SelloSeguridad);       // no rota el sello: al reactivar, el token vuelve a servir
        Assert.Contains(_e.LogEstudiantes.Entradas, l => l.Evento.Id == 2103 && l.Mensaje.Contains("UsuarioId=41", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CambiarEstado_Reactivar_ConUsuario_ReactivaAmbos()
    {
        var u = UsuarioEstudiante(42, activo: false);
        var a = _e.Almacen.AgregarEstudiante("C-1", "Uno", "uno@qa.aulacheck.test", activo: false, usuario: u);

        var r = await _e.Estudiantes().CambiarEstadoAsync(a.Id, true);

        Assert.True(r.Valor!.Activo);
        Assert.True(u.Activo);
        Assert.Equal(1, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task CambiarEstado_FalloAlGuardar_NoEncontrado_YNingunoCambia()
    {
        var u = UsuarioEstudiante(43);
        var a = _e.Almacen.AgregarEstudiante("C-1", "Uno", "uno@qa.aulacheck.test", usuario: u);
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.RegistroInexistente);

        var r = await _e.Estudiantes().CambiarEstadoAsync(a.Id, false);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.True(_e.Almacen.Estudiantes[a.Id].Activo);
        Assert.True(u.Activo);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999_999)]
    public async Task CambiarEstado_Inexistente_NoEncontrado(int id)
        => Assert.Equal(TipoResultado.NoEncontrado, (await _e.Estudiantes().CambiarEstadoAsync(id, false)).Tipo);

    // ---------- Eliminar ----------

    [Fact]
    public async Task Eliminar_SinDependencias_Ok()
    {
        var a = _e.Alumno("C-1");

        var r = await _e.Estudiantes().EliminarAsync(a.Id);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.False(_e.Almacen.Estudiantes.ContainsKey(a.Id));
        Assert.Contains(_e.LogEstudiantes.Entradas, l => l.Evento.Id == 2104);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999_999)]
    public async Task Eliminar_Inexistente_NoEncontrado(int id)
        => Assert.Equal(TipoResultado.NoEncontrado, (await _e.Estudiantes().EliminarAsync(id)).Tipo);

    [Theory]
    [InlineData("matriculas", "matrículas")]
    [InlineData("participaciones", "participaciones")]
    [InlineData("asistencias", "asistencias")]
    [InlineData("eventos", "eventos de reuniones virtuales")]
    [InlineData("vinculos", "vínculos con fuentes externas")]
    [InlineData("usuario", "un usuario vinculado")]
    public async Task Eliminar_ConDependencia_Conflicto_QueLaNombraYSugiereDesactivar(string dependencia, string texto)
    {
        var a = dependencia == "usuario"
            ? _e.Almacen.AgregarEstudiante("C-1", "Uno", "uno@qa.aulacheck.test", usuario: UsuarioEstudiante(44))
            : _e.Alumno("C-1");
        switch (dependencia)
        {
            case "matriculas":
                _e.Almacen.AgregarMatricula(_e.Asignatura().Id, a.Id, EstadoMatricula.Retirada);
                break;
            case "participaciones":
                _e.Almacen.EstudiantesConParticipaciones.Add(a.Id);
                break;
            case "asistencias":
                _e.Almacen.EstudiantesConAsistencias.Add(a.Id);
                break;
            case "eventos":
                _e.Almacen.EstudiantesConEventos.Add(a.Id);
                break;
            case "vinculos":
                _e.Almacen.EstudiantesConVinculos.Add(a.Id);
                break;
        }

        var r = await _e.Estudiantes().EliminarAsync(a.Id);

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal($"No se puede eliminar el estudiante porque tiene {texto}. Desactívelo en su lugar.", r.Detalle);
        Assert.True(_e.Almacen.Estudiantes.ContainsKey(a.Id));
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Eliminar_VariasDependencias_LasEnumeraTodas()
    {
        var a = _e.Almacen.AgregarEstudiante("C-1", "Uno", "uno@qa.aulacheck.test", usuario: UsuarioEstudiante(45));
        _e.Almacen.AgregarMatricula(_e.Asignatura().Id, a.Id);
        _e.Almacen.EstudiantesConAsistencias.Add(a.Id);

        var r = await _e.Estudiantes().EliminarAsync(a.Id);

        Assert.Equal("No se puede eliminar el estudiante porque tiene matrículas, asistencias, un usuario vinculado. Desactívelo en su lugar.", r.Detalle);
    }

    [Fact]
    public async Task Eliminar_CarreraDependenciaCreadaAlGuardar_Conflicto()
    {
        var a = _e.Alumno("C-1");
        var asignatura = _e.Asignatura();
        _e.Almacen.AntesDeGuardar = alm => alm.AgregarMatricula(asignatura.Id, a.Id);

        var r = await _e.Estudiantes().EliminarAsync(a.Id);

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Contains("matrículas", r.Detalle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Eliminar_CarreraBorradoAlaVez_NoEncontrado()
    {
        var a = _e.Alumno("C-1");
        _e.Almacen.AntesDeGuardar = alm => alm.Estudiantes.Remove(a.Id);

        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Estudiantes().EliminarAsync(a.Id)).Tipo);
    }

    [Fact]
    public async Task Logs_NuncaIncluyenNumeroDeCuentaNiCorreo()
    {
        var r = await _e.Estudiantes().CrearAsync(Datos("C-PRIVADO", "Nombre Privado", "privado@qa.aulacheck.test"));
        await _e.Estudiantes().CambiarEstadoAsync(r.Valor!.Id, false);
        await _e.Estudiantes().EliminarAsync(r.Valor.Id);

        Assert.All(_e.LogEstudiantes.Entradas, l =>
        {
            Assert.DoesNotContain("PRIVADO", l.Mensaje, StringComparison.OrdinalIgnoreCase);
        });
    }
}
