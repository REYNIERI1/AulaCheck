using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Academico;

/// <summary>
/// <see cref="AsignaturasService"/> (Fase 4, parte B) con el almacén en memoria: todos los resultados, el orden de
/// comprobación del contrato (400 → 422 → 409), el alcance del Docente (ajena → NoEncontrado) y las carreras
/// traducidas por la unidad de trabajo.
/// </summary>
public sealed class AsignaturasServiceTests
{
    private readonly EntornoAcademico _e = new();

    private static DatosAsignatura Datos(string codigo = "NUEVA", string nombre = "Nueva", string seccion = "A", string periodo = "2026-III", int docente = EntornoAcademico.Docente1)
        => new(codigo, nombre, seccion, periodo, docente);

    // ---------- Listar ----------

    [Fact]
    public async Task Listar_Administrador_SinFiltroDeDocente_YNormalizaBusquedaYPeriodo()
    {
        _e.Asignatura("PM1");
        _e.Asignatura("BD1", EntornoAcademico.Docente2);

        var pagina = await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(1, 20, "  pm  ", "  2026-III ", true), EntornoAcademico.Admin);

        var filtro = _e.Almacen.UltimoFiltroAsignaturas!;
        Assert.Null(filtro.DocenteId);
        Assert.Equal("pm", filtro.Buscar);
        Assert.Equal("2026-III", filtro.Periodo);
        Assert.True(filtro.Activa);
        Assert.Equal("PM1", Assert.Single(pagina.Items).Codigo);
        Assert.Equal(1, pagina.Total);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Listar_BusquedaYPeriodoVacios_SinFiltro(string? texto)
    {
        _e.Asignatura("PM1");

        var pagina = await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(1, 20, texto, texto, null), EntornoAcademico.Admin);

        Assert.Null(_e.Almacen.UltimoFiltroAsignaturas!.Buscar);
        Assert.Null(_e.Almacen.UltimoFiltroAsignaturas!.Periodo);
        Assert.Single(pagina.Items);
    }

    [Theory]
    [InlineData("50%")]
    [InlineData("a_b")]
    [InlineData("[x]")]
    [InlineData("\\")]
    public async Task Listar_LosComodinesLleganSinTransformar_AlRepositorio(string buscar)
    {
        // El escape de % _ [ y \ es responsabilidad del repositorio (Listados.PatronContiene, ver ListadosTests):
        // el servicio solo recorta. Si escapara también aquí, el texto se escaparía dos veces.
        await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(1, 20, " " + buscar + " ", null, null), EntornoAcademico.Admin);

        Assert.Equal(buscar, _e.Almacen.UltimoFiltroAsignaturas!.Buscar);
    }

    [Fact]
    public async Task Listar_Docente_SoloLasSuyas()
    {
        _e.Asignatura("PM1");
        _e.Asignatura("BD1", EntornoAcademico.Docente2);

        var pagina = await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(1, 20, null, null, null), EntornoAcademico.DocenteUno);

        Assert.Equal(EntornoAcademico.Docente1, _e.Almacen.UltimoFiltroAsignaturas!.DocenteId);
        Assert.Equal("PM1", Assert.Single(pagina.Items).Codigo);
    }

    [Fact]
    public async Task Listar_DocenteSinPerfil_YEstudiante_PaginaVaciaSinConsultarElRepositorio()
    {
        _e.Asignatura("PM1");

        var sinPerfil = await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(2, 7, null, null, null), EntornoAcademico.DocenteSinPerfil);
        var estudiante = await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(1, 20, null, null, null), EntornoAcademico.Estudiante);

        Assert.Empty(sinPerfil.Items);
        Assert.Equal(0, sinPerfil.Total);
        Assert.Equal(2, sinPerfil.NumeroPagina);
        Assert.Equal(7, sinPerfil.Tamano);
        Assert.Empty(estudiante.Items);
        Assert.False(_e.Llamo("Asignaturas.Listar"));
    }

    [Fact]
    public async Task Listar_PaginaPosteriorALaUltima_ItemsVaciosYTotalReal()
    {
        for (var i = 0; i < 5; i++)
        {
            _e.Asignatura("C" + i);
        }

        var pagina = await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(3, 2, null, null, null), EntornoAcademico.Admin);
        var fuera = await _e.Asignaturas().ListarAsync(new ConsultaAsignaturas(4, 2, null, null, null), EntornoAcademico.Admin);

        Assert.Equal(["C4"], pagina.Items.Select(a => a.Codigo));
        Assert.Empty(fuera.Items);
        Assert.Equal(5, fuera.Total);
    }

    [Fact]
    public async Task Listar_ConsultaNula_Lanza()
        => await Assert.ThrowsAsync<ArgumentNullException>(() => _e.Asignaturas().ListarAsync(null!, EntornoAcademico.Admin));

    // ---------- Obtener ----------

    [Fact]
    public async Task Obtener_Administrador_Ok_ConDocenteYMatriculasActivas()
    {
        var a = _e.Asignatura("PM1");
        var e1 = _e.Alumno("C-1");
        var e2 = _e.Alumno("C-2");
        _e.Almacen.AgregarMatricula(a.Id, e1.Id);
        _e.Almacen.AgregarMatricula(a.Id, e2.Id, EstadoMatricula.Retirada);

        var r = await _e.Asignaturas().ObtenerAsync(a.Id, EntornoAcademico.Admin);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Equal(new DocenteResumen(EntornoAcademico.Docente1, "Docente Uno", "D-01"), r.Valor!.Docente);
        Assert.Equal(1, r.Valor.EstudiantesMatriculados); // solo las Activas
    }

    [Fact]
    public async Task Obtener_Inexistente_NoEncontrado()
    {
        var r = await _e.Asignaturas().ObtenerAsync(424242, EntornoAcademico.Admin);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
        Assert.False(r.EsCorrecto);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Obtener_IdNoPositivo_NoEncontradoSinConsultar(int id)
    {
        var r = await _e.Asignaturas().ObtenerAsync(id, EntornoAcademico.Admin);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.False(_e.Llamo("Asignaturas."));
    }

    [Fact]
    public async Task Obtener_DocentePropia_Ok_YAjena_NoEncontradoConElMismoMensaje()
    {
        var propia = _e.Asignatura("PM1");
        var ajena = _e.Asignatura("RED", EntornoAcademico.Docente2);

        var ok = await _e.Asignaturas().ObtenerAsync(propia.Id, EntornoAcademico.DocenteUno);
        var r = await _e.Asignaturas().ObtenerAsync(ajena.Id, EntornoAcademico.DocenteUno);
        var inexistente = await _e.Asignaturas().ObtenerAsync(999_999, EntornoAcademico.DocenteUno);

        Assert.Equal(TipoResultado.Ok, ok.Tipo);
        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);

        // Misma respuesta que una inexistente: no revela que existe.
        Assert.Equal(inexistente.Detalle, r.Detalle);
    }

    [Fact]
    public async Task Obtener_DocenteSinPerfil_YEstudiante_NoEncontrado()
    {
        var a = _e.Asignatura("PM1");

        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Asignaturas().ObtenerAsync(a.Id, EntornoAcademico.DocenteSinPerfil)).Tipo);
        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Asignaturas().ObtenerAsync(a.Id, EntornoAcademico.Estudiante)).Tipo);
    }

    [Fact]
    public async Task Obtener_SolicitanteNulo_Lanza()
        => await Assert.ThrowsAsync<ArgumentNullException>(() => _e.Asignaturas().ObtenerAsync(1, null!));

    // ---------- Crear ----------

    [Fact]
    public async Task Crear_Creado_ActivaConTextosRecortados()
    {
        var r = await _e.Asignaturas().CrearAsync(Datos("  NUEVA ", "  Nombre  ", " B ", " 2026-III "));

        Assert.Equal(TipoResultado.Creado, r.Tipo);
        Assert.True(r.EsCorrecto);
        var v = r.Valor!;
        Assert.True(v.Id > 0);
        Assert.Equal(("NUEVA", "Nombre", "B", "2026-III", true, 0), (v.Codigo, v.Nombre, v.Seccion, v.Periodo, v.Activa, v.EstudiantesMatriculados));
        Assert.Equal(EntornoAcademico.Docente1, v.Docente.Id);
        Assert.True(_e.Almacen.Asignaturas.ContainsKey(v.Id));
        Assert.Contains(_e.LogAsignaturas.Entradas, l => l.Evento.Id == 2001 && l.Mensaje.Contains($"AsignaturaId={v.Id}", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", "Nombre", "A", "P", "Codigo")]
    [InlineData("   ", "Nombre", "A", "P", "Codigo")]
    [InlineData("C", "", "A", "P", "Nombre")]
    [InlineData("C", "Nombre", "", "P", "Seccion")]
    [InlineData("C", "Nombre", "A", "", "Periodo")]
    [InlineData("123456789012345678901", "Nombre", "A", "P", "Codigo")]
    [InlineData("C", "Nombre", "12345678901", "P", "Seccion")]
    [InlineData("C", "Nombre", "A", "123456789012345678901", "Periodo")]
    public async Task Crear_DatoInvalido_Validacion_ConLaClaveDeLaPropiedad(string codigo, string nombre, string seccion, string periodo, string clave)
    {
        var r = await _e.Asignaturas().CrearAsync(Datos(codigo, nombre, seccion, periodo));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        var mensajes = Assert.Single(r.Errores).Value;
        Assert.Equal(clave, Assert.Single(r.Errores).Key);
        Assert.DoesNotContain("(Parameter", Assert.Single(mensajes), StringComparison.Ordinal);
        Assert.False(_e.Llamo("Asignaturas."));
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Crear_NombreDe151_Validacion_Y150EsElLimite()
    {
        Assert.Equal(TipoResultado.Validacion, (await _e.Asignaturas().CrearAsync(Datos(nombre: new string('n', 151)))).Tipo);
        Assert.Equal(TipoResultado.Creado, (await _e.Asignaturas().CrearAsync(Datos(nombre: new string('n', 150)))).Tipo);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    public async Task Crear_DocenteNoPositivo_Validacion_ComoActualizar(int docente)
    {
        // Regresión O-B2: crear y actualizar responden igual (Validacion con la clave DocenteId), sin ir al repositorio.
        var r = await _e.Asignaturas().CrearAsync(Datos(docente: docente));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.Equal("DocenteId", Assert.Single(r.Errores).Key);
        Assert.False(_e.Llamo("Asignaturas."));
    }

    [Fact]
    public async Task Crear_DocenteInexistente_NoProcesable()
    {
        var r = await _e.Asignaturas().CrearAsync(Datos(docente: 777));

        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeDocenteInexistente, r.Detalle);
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Crear_Duplicado_Conflicto_ConMensajeQueLoExplica()
    {
        _e.Asignatura("PM1", seccion: "A", periodo: "2026-III");

        var r = await _e.Asignaturas().CrearAsync(Datos("PM1", seccion: "A", periodo: "2026-III", docente: EntornoAcademico.Docente2));

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal("Ya existe una asignatura con el código 'PM1', la sección 'A' y el periodo '2026-III'.", r.Detalle);
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Crear_MismoCodigoEnOtraSeccionOPeriodo_Creado()
    {
        _e.Asignatura("PM1", seccion: "A", periodo: "2026-III");

        Assert.Equal(TipoResultado.Creado, (await _e.Asignaturas().CrearAsync(Datos("PM1", seccion: "B"))).Tipo);
        Assert.Equal(TipoResultado.Creado, (await _e.Asignaturas().CrearAsync(Datos("PM1", periodo: "2027-I"))).Tipo);
    }

    [Fact]
    public async Task Crear_Orden_ValidacionAntesQueDocenteInexistente()
    {
        var r = await _e.Asignaturas().CrearAsync(Datos(codigo: "", docente: 777));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
    }

    [Fact]
    public async Task Crear_Orden_DocenteInexistente422AntesQueDuplicado409()
    {
        _e.Asignatura("PM1", seccion: "A", periodo: "2026-III");

        var r = await _e.Asignaturas().CrearAsync(Datos("PM1", seccion: "A", periodo: "2026-III", docente: 777));

        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.True(_e.Indice("Asignaturas.ExisteDocente") >= 0);
        Assert.Equal(-1, _e.Indice("Asignaturas.ExisteDuplicado"));
    }

    [Fact]
    public async Task Crear_CarreraPorDuplicado_AlGuardar_Conflicto()
    {
        // Otra petición simultánea pasó la misma comprobación previa: la base responde 2601 al guardar.
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.Duplicado);

        var r = await _e.Asignaturas().CrearAsync(Datos("RACE"));

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Contains("'RACE'", r.Detalle, StringComparison.Ordinal);
        Assert.DoesNotContain(_e.Almacen.Asignaturas.Values, a => a.Codigo == "RACE");
    }

    [Fact]
    public async Task Crear_CarreraPorDocenteBorrado_AlGuardar_NoProcesable()
    {
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.ReferenciaInvalida);

        var r = await _e.Asignaturas().CrearAsync(Datos());

        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeDocenteInexistente, r.Detalle);
    }

    [Fact]
    public async Task Crear_DatosNulos_Lanza()
        => await Assert.ThrowsAsync<ArgumentNullException>(() => _e.Asignaturas().CrearAsync(null!));

    // ---------- Actualizar ----------

    [Fact]
    public async Task Actualizar_Ok_CambiaDatosYDocente_SinCambiarElEstado()
    {
        var a = _e.Asignatura("PM1", activa: false);

        var r = await _e.Asignaturas().ActualizarAsync(a.Id, Datos(" PM2 ", " Otro ", " B ", " 2027-I ", EntornoAcademico.Docente2));

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Equal(("PM2", "Otro", "B", "2027-I", false, EntornoAcademico.Docente2), (r.Valor!.Codigo, r.Valor.Nombre, r.Valor.Seccion, r.Valor.Periodo, r.Valor.Activa, r.Valor.Docente.Id));
        Assert.Equal("PM2", _e.Almacen.Asignaturas[a.Id].Codigo);
        Assert.Contains(_e.LogAsignaturas.Entradas, l => l.Evento.Id == 2002);
    }

    [Fact]
    public async Task Actualizar_ConSusMismosDatos_Ok_NoSeConsideraDuplicadoDeSiMisma()
    {
        var a = _e.Asignatura("PM1", seccion: "A", periodo: "2026-III");

        var r = await _e.Asignaturas().ActualizarAsync(a.Id, Datos("PM1", "Otro nombre", "A", "2026-III"));

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Contains($"Asignaturas.ExisteDuplicado(PM1,A,2026-III,{a.Id})", _e.Almacen.Llamadas);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(999_999)]
    public async Task Actualizar_Inexistente_NoEncontrado(int id)
    {
        var r = await _e.Asignaturas().ActualizarAsync(id, Datos());

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
    }

    [Fact]
    public async Task Actualizar_Orden_NoEncontradoAntesQueValidacion()
    {
        // El PUT busca primero la asignatura; con datos inválidos sobre un id inexistente responde NoEncontrado.
        // (En la API, la validación de DataAnnotations del cuerpo ya respondió 400 antes de llegar aquí.)
        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Asignaturas().ActualizarAsync(999_999, Datos(codigo: ""))).Tipo);
    }

    [Fact]
    public async Task Actualizar_Validacion_NoModificaNada()
    {
        var a = _e.Asignatura("PM1");

        var r = await _e.Asignaturas().ActualizarAsync(a.Id, Datos("NUEVO", "", "A", "P"));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.Equal("Nombre", Assert.Single(r.Errores).Key);
        Assert.Equal("PM1", _e.Almacen.Asignaturas[a.Id].Codigo); // la entidad no quedó a medias
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Actualizar_DocenteCero_Validacion_DocenteId()
    {
        var a = _e.Asignatura("PM1");

        var r = await _e.Asignaturas().ActualizarAsync(a.Id, Datos(docente: 0));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.Equal("DocenteId", Assert.Single(r.Errores).Key);
    }

    [Fact]
    public async Task Actualizar_DocenteInexistente_NoProcesable_YNoGuarda()
    {
        var a = _e.Asignatura("PM1");

        var r = await _e.Asignaturas().ActualizarAsync(a.Id, Datos(docente: 777));

        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(EntornoAcademico.Docente1, _e.Almacen.Asignaturas[a.Id].DocenteId);
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Actualizar_QueCreaUnDuplicado_Conflicto_YNoGuarda()
    {
        _e.Asignatura("PM1", seccion: "A", periodo: "2026-III");
        var b = _e.Asignatura("BD1", seccion: "A", periodo: "2026-III");

        var r = await _e.Asignaturas().ActualizarAsync(b.Id, Datos("PM1", "x", "A", "2026-III"));

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal("BD1", _e.Almacen.Asignaturas[b.Id].Codigo);
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Actualizar_CarreraDuplicadoAlGuardar_Conflicto()
    {
        var a = _e.Asignatura("PM1");
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.Duplicado);

        Assert.Equal(TipoResultado.Conflicto, (await _e.Asignaturas().ActualizarAsync(a.Id, Datos("X"))).Tipo);
        Assert.Equal("PM1", _e.Almacen.Asignaturas[a.Id].Codigo);
    }

    [Fact]
    public async Task Actualizar_CarreraAsignaturaBorradaAlGuardar_NoEncontrado()
    {
        var a = _e.Asignatura("PM1");
        _e.Almacen.AntesDeGuardar = alm => alm.Asignaturas.Remove(a.Id);

        var r = await _e.Asignaturas().ActualizarAsync(a.Id, Datos("X"));

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
    }

    [Fact]
    public async Task Actualizar_CarreraDocenteBorradoAlGuardar_NoProcesable()
    {
        var a = _e.Asignatura("PM1");
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.ReferenciaInvalida);

        Assert.Equal(TipoResultado.NoProcesable, (await _e.Asignaturas().ActualizarAsync(a.Id, Datos("X"))).Tipo);
    }

    // ---------- Cambiar estado ----------

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task CambiarEstado_Ok_EsIdempotente(bool inicial, bool nuevo)
    {
        var a = _e.Asignatura("PM1", activa: inicial);

        var r = await _e.Asignaturas().CambiarEstadoAsync(a.Id, nuevo);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Equal(nuevo, r.Valor!.Activa);
        Assert.Equal(nuevo, _e.Almacen.Asignaturas[a.Id].Activa);
        Assert.Contains(_e.LogAsignaturas.Entradas, l => l.Evento.Id == 2003);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999_999)]
    public async Task CambiarEstado_Inexistente_NoEncontrado(int id)
        => Assert.Equal(TipoResultado.NoEncontrado, (await _e.Asignaturas().CambiarEstadoAsync(id, false)).Tipo);

    [Fact]
    public async Task CambiarEstado_FalloAlGuardar_NoEncontrado()
    {
        var a = _e.Asignatura("PM1");
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.RegistroInexistente);

        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Asignaturas().CambiarEstadoAsync(a.Id, false)).Tipo);
        Assert.True(_e.Almacen.Asignaturas[a.Id].Activa);
    }

    // ---------- Eliminar ----------

    [Fact]
    public async Task Eliminar_SinDependencias_Ok_YDesaparece()
    {
        var a = _e.Asignatura("PM1");

        var r = await _e.Asignaturas().EliminarAsync(a.Id);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Same(Vacio.Valor, r.Valor);
        Assert.False(_e.Almacen.Asignaturas.ContainsKey(a.Id));
        Assert.Contains(_e.LogAsignaturas.Entradas, l => l.Evento.Id == 2004);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999_999)]
    public async Task Eliminar_Inexistente_NoEncontrado(int id)
        => Assert.Equal(TipoResultado.NoEncontrado, (await _e.Asignaturas().EliminarAsync(id)).Tipo);

    [Theory]
    [InlineData(true, false, false, "No se puede eliminar la asignatura porque tiene matrículas. Desactívela en su lugar.")]
    [InlineData(false, true, false, "No se puede eliminar la asignatura porque tiene sesiones de clase. Desactívela en su lugar.")]
    [InlineData(false, false, true, "No se puede eliminar la asignatura porque tiene vínculos con fuentes externas. Desactívela en su lugar.")]
    [InlineData(true, true, true, "No se puede eliminar la asignatura porque tiene matrículas, sesiones de clase, vínculos con fuentes externas. Desactívela en su lugar.")]
    public async Task Eliminar_ConDependencias_Conflicto_QueLasEnumera(bool matriculas, bool sesiones, bool vinculos, string esperado)
    {
        var a = _e.Asignatura("PM1");
        if (matriculas)
        {
            // También cuenta una matrícula Retirada (es historial).
            _e.Almacen.AgregarMatricula(a.Id, _e.Alumno().Id, EstadoMatricula.Retirada);
        }

        if (sesiones)
        {
            _e.Almacen.AsignaturasConSesiones.Add(a.Id);
        }

        if (vinculos)
        {
            _e.Almacen.AsignaturasConVinculos.Add(a.Id);
        }

        var r = await _e.Asignaturas().EliminarAsync(a.Id);

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal(esperado, r.Detalle);
        Assert.True(_e.Almacen.Asignaturas.ContainsKey(a.Id));
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Eliminar_CarreraDependenciaCreadaAlGuardar_Conflicto()
    {
        var a = _e.Asignatura("PM1");
        var alumno = _e.Alumno();
        _e.Almacen.AntesDeGuardar = alm => alm.AgregarMatricula(a.Id, alumno.Id);

        var r = await _e.Asignaturas().EliminarAsync(a.Id);

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Contains("matrículas", r.Detalle, StringComparison.Ordinal);
        Assert.True(_e.Almacen.Asignaturas.ContainsKey(a.Id));
    }

    [Fact]
    public async Task Eliminar_CarreraBorradaAlaVez_NoEncontrado()
    {
        var a = _e.Asignatura("PM1");
        _e.Almacen.AntesDeGuardar = alm => alm.Asignaturas.Remove(a.Id);

        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Asignaturas().EliminarAsync(a.Id)).Tipo);
    }

    [Fact]
    public async Task Logs_NoIncluyenTextosDeLaAsignatura()
    {
        var r = await _e.Asignaturas().CrearAsync(Datos("SECRETO-COD", "Nombre secreto"));
        await _e.Asignaturas().ActualizarAsync(r.Valor!.Id, Datos("SECRETO-2", "Otro secreto"));

        Assert.All(_e.LogAsignaturas.Entradas, l =>
        {
            Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Information, l.Nivel);
            Assert.DoesNotContain("SECRETO", l.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("secreto", l.Mensaje, StringComparison.Ordinal);
        });
    }
}
