using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests.Academico;

/// <summary>
/// <see cref="MatriculasService"/> (Fase 4, parte B): alta (201), reactivación (200), 409, 422, orden de
/// comprobación (404 → 422 → 409/reactivación), retiro y reactivación por PATCH y alcance del Docente.
/// </summary>
public sealed class MatriculasServiceTests
{
    private readonly EntornoAcademico _e = new();

    // ---------- Listar ----------

    [Fact]
    public async Task Listar_Administrador_TodasOrdenadasPorNumeroDeCuenta_YFiltroDeEstado()
    {
        var a = _e.Asignatura();
        var e2 = _e.Alumno("C-2");
        var e1 = _e.Alumno("C-1");
        _e.Almacen.AgregarMatricula(a.Id, e2.Id);
        _e.Almacen.AgregarMatricula(a.Id, e1.Id, EstadoMatricula.Retirada);

        var todas = await _e.Matriculas().ListarAsync(a.Id, null, EntornoAcademico.Admin);
        var retiradas = await _e.Matriculas().ListarAsync(a.Id, EstadoMatricula.Retirada, EntornoAcademico.Admin);

        Assert.Equal(TipoResultado.Ok, todas.Tipo);
        Assert.Equal(["C-1", "C-2"], todas.Valor!.Select(m => m.NumeroCuenta));
        Assert.Equal("Retirada", Assert.Single(retiradas.Valor!).Estado);
    }

    [Fact]
    public async Task Listar_AsignaturaSinMatriculas_OkVacia()
    {
        var r = await _e.Matriculas().ListarAsync(_e.Asignatura().Id, null, EntornoAcademico.Admin);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Empty(r.Valor!);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999_999)]
    public async Task Listar_AsignaturaInexistente_NoEncontrado(int id)
    {
        var r = await _e.Matriculas().ListarAsync(id, null, EntornoAcademico.Admin);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
    }

    [Fact]
    public async Task Listar_DocentePropia_Ok_Ajena_NoEncontrado_SinConsultarSusMatriculas()
    {
        var propia = _e.Asignatura("PM1");
        var ajena = _e.Asignatura("RED", EntornoAcademico.Docente2);
        _e.Almacen.AgregarMatricula(ajena.Id, _e.Alumno().Id);

        var ok = await _e.Matriculas().ListarAsync(propia.Id, null, EntornoAcademico.DocenteUno);
        var r = await _e.Matriculas().ListarAsync(ajena.Id, null, EntornoAcademico.DocenteUno);

        Assert.Equal(TipoResultado.Ok, ok.Tipo);
        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
        Assert.DoesNotContain($"Matriculas.Listar({ajena.Id},)", _e.Almacen.Llamadas);
    }

    [Fact]
    public async Task Listar_DocenteSinPerfil_YEstudiante_NoEncontrado()
    {
        var a = _e.Asignatura();

        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Matriculas().ListarAsync(a.Id, null, EntornoAcademico.DocenteSinPerfil)).Tipo);
        Assert.Equal(TipoResultado.NoEncontrado, (await _e.Matriculas().ListarAsync(a.Id, null, EntornoAcademico.Estudiante)).Tipo);
        Assert.False(_e.Llamo("Asignaturas.ObtenerEstado"));
    }

    // ---------- Matricular ----------

    [Fact]
    public async Task Matricular_Nueva_Creado_ConLaFechaDelReloj()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno("C-1");

        var r = await _e.Matriculas().MatricularAsync(a.Id, e.Id);

        Assert.Equal(TipoResultado.Creado, r.Tipo);
        Assert.Equal(new MatriculaDetalle(a.Id, e.Id, "C-1", "Estudiante C-1", "c-1@qa.aulacheck.test", "Activa", EntornoAcademico.Ahora.UtcDateTime), r.Valor);
        Assert.Equal(DateTimeKind.Utc, _e.Almacen.Matriculas[(a.Id, e.Id)].FechaMatriculaUtc.Kind);
        Assert.Contains(_e.LogMatriculas.Entradas, l => l.Evento.Id == 2201);
    }

    [Fact]
    public async Task Matricular_AsignaturaInexistente_NoEncontrado()
    {
        var r = await _e.Matriculas().MatricularAsync(999_999, _e.Alumno().Id);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
    }

    [Fact]
    public async Task Matricular_EstudianteInexistente_NoEncontrado()
    {
        var r = await _e.Matriculas().MatricularAsync(_e.Asignatura().Id, 999_999);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(EstudiantesService.MensajeNoEncontrado, r.Detalle);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, -1)]
    public async Task Matricular_IdsNoPositivos_NoEncontrado(int asignaturaId, int estudianteId)
        => Assert.Equal(TipoResultado.NoEncontrado, (await _e.Matriculas().MatricularAsync(asignaturaId, estudianteId)).Tipo);

    [Fact]
    public async Task Matricular_AsignaturaInactiva_NoProcesable()
    {
        var r = await _e.Matriculas().MatricularAsync(_e.Asignatura(activa: false).Id, _e.Alumno().Id);

        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(MatriculasService.MensajeAsignaturaInactiva, r.Detalle);
        Assert.Empty(_e.Almacen.Matriculas);
    }

    [Fact]
    public async Task Matricular_EstudianteInactivo_NoProcesable()
    {
        var r = await _e.Matriculas().MatricularAsync(_e.Asignatura().Id, _e.Alumno(activo: false).Id);

        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(MatriculasService.MensajeEstudianteInactivo, r.Detalle);
    }

    [Fact]
    public async Task Matricular_Orden_404DeAsignaturaAntesQue404DeEstudiante()
    {
        var r = await _e.Matriculas().MatricularAsync(999_999, 888_888);

        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
    }

    [Fact]
    public async Task Matricular_Orden_404DeEstudianteAntesQue422DeAsignaturaInactiva()
    {
        var r = await _e.Matriculas().MatricularAsync(_e.Asignatura(activa: false).Id, 888_888);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(EstudiantesService.MensajeNoEncontrado, r.Detalle);
    }

    [Fact]
    public async Task Matricular_Orden_AmbosInactivos_InformaLaAsignatura()
    {
        var r = await _e.Matriculas().MatricularAsync(_e.Asignatura(activa: false).Id, _e.Alumno(activo: false).Id);

        Assert.Equal(MatriculasService.MensajeAsignaturaInactiva, r.Detalle);
    }

    [Fact]
    public async Task Matricular_YaActiva_Conflicto()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno();
        _e.Almacen.AgregarMatricula(a.Id, e.Id);

        var r = await _e.Matriculas().MatricularAsync(a.Id, e.Id);

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal(MatriculasService.MensajeYaMatriculado, r.Detalle);
        Assert.Equal(0, _e.Almacen.Guardados);
    }

    [Fact]
    public async Task Matricular_ActivaEnAsignaturaInactiva_NoProcesable_422AntesQue409()
    {
        var a = _e.Asignatura(activa: false);
        var e = _e.Alumno();
        _e.Almacen.AgregarMatricula(a.Id, e.Id);

        Assert.Equal(TipoResultado.NoProcesable, (await _e.Matriculas().MatricularAsync(a.Id, e.Id)).Tipo);
    }

    [Fact]
    public async Task Matricular_Retirada_SeReactiva_Ok_NoCreado_ConservaLaFecha()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno();
        var fecha = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        _e.Almacen.AgregarMatricula(a.Id, e.Id, EstadoMatricula.Retirada, fecha);

        var r = await _e.Matriculas().MatricularAsync(a.Id, e.Id);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Equal("Activa", r.Valor!.Estado);
        Assert.Equal(fecha, r.Valor.FechaMatriculaUtc);
        Assert.Single(_e.Almacen.Matriculas);
        Assert.Contains(_e.LogMatriculas.Entradas, l => l.Evento.Id == 2202);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Matricular_RetiradaConParticipanteInactivo_NoProcesable_YSigueRetirada(bool asignaturaActiva, bool estudianteActivo)
    {
        var a = _e.Asignatura(activa: asignaturaActiva);
        var e = _e.Alumno(activo: estudianteActivo);
        _e.Almacen.AgregarMatricula(a.Id, e.Id, EstadoMatricula.Retirada);

        Assert.Equal(TipoResultado.NoProcesable, (await _e.Matriculas().MatricularAsync(a.Id, e.Id)).Tipo);
        Assert.Equal(EstadoMatricula.Retirada, _e.Almacen.Matriculas[(a.Id, e.Id)].Estado);
    }

    [Fact]
    public async Task Matricular_CarreraDuplicadoAlGuardar_Conflicto()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno();
        _e.Almacen.AntesDeGuardar = alm =>
        {
            alm.AntesDeGuardar = null;
            alm.AgregarMatricula(a.Id, e.Id);
        };

        var r = await _e.Matriculas().MatricularAsync(a.Id, e.Id);

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Single(_e.Almacen.Matriculas);
    }

    [Fact]
    public async Task Matricular_CarreraAsignaturaBorradaAlGuardar_NoEncontrado()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno();
        _e.Almacen.AntesDeGuardar = alm => alm.Asignaturas.Remove(a.Id);

        var r = await _e.Matriculas().MatricularAsync(a.Id, e.Id);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
    }

    [Fact]
    public async Task Matricular_CarreraFkSinCausaVisible_NoEncontradoDeMatricula()
    {
        _e.Almacen.GuardadosForzados.Enqueue(ResultadoGuardado.ReferenciaInvalida);

        var r = await _e.Matriculas().MatricularAsync(_e.Asignatura().Id, _e.Alumno().Id);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(MatriculasService.MensajeMatriculaNoEncontrada, r.Detalle);
    }

    // ---------- Cambiar estado (PATCH) ----------

    [Fact]
    public async Task CambiarEstado_Retirar_Ok()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno();
        _e.Almacen.AgregarMatricula(a.Id, e.Id);

        var r = await _e.Matriculas().CambiarEstadoAsync(a.Id, e.Id, EstadoMatricula.Retirada);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Equal("Retirada", r.Valor!.Estado);
        Assert.Equal(EstadoMatricula.Retirada, _e.Almacen.Matriculas[(a.Id, e.Id)].Estado);
        Assert.Contains(_e.LogMatriculas.Entradas, l => l.Evento.Id == 2203);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task CambiarEstado_RetirarSiempreSePermite_AunqueHayaInactivos(bool asignaturaActiva, bool estudianteActivo)
    {
        var a = _e.Asignatura(activa: asignaturaActiva);
        var e = _e.Alumno(activo: estudianteActivo);
        _e.Almacen.AgregarMatricula(a.Id, e.Id);

        Assert.Equal(TipoResultado.Ok, (await _e.Matriculas().CambiarEstadoAsync(a.Id, e.Id, EstadoMatricula.Retirada)).Tipo);
    }

    [Fact]
    public async Task CambiarEstado_Reactivar_Ok()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno();
        _e.Almacen.AgregarMatricula(a.Id, e.Id, EstadoMatricula.Retirada);

        var r = await _e.Matriculas().CambiarEstadoAsync(a.Id, e.Id, EstadoMatricula.Activa);

        Assert.Equal("Activa", r.Valor!.Estado);
    }

    [Theory]
    [InlineData(false, true, MatriculasService.MensajeAsignaturaInactiva)]
    [InlineData(true, false, MatriculasService.MensajeEstudianteInactivo)]
    public async Task CambiarEstado_ReactivarConInactivos_NoProcesable(bool asignaturaActiva, bool estudianteActivo, string mensaje)
    {
        var a = _e.Asignatura(activa: asignaturaActiva);
        var e = _e.Alumno(activo: estudianteActivo);
        _e.Almacen.AgregarMatricula(a.Id, e.Id, EstadoMatricula.Retirada);

        var r = await _e.Matriculas().CambiarEstadoAsync(a.Id, e.Id, EstadoMatricula.Activa);

        Assert.Equal(TipoResultado.NoProcesable, r.Tipo);
        Assert.Equal(mensaje, r.Detalle);
        Assert.Equal(EstadoMatricula.Retirada, _e.Almacen.Matriculas[(a.Id, e.Id)].Estado);
    }

    [Theory]
    [InlineData(EstadoMatricula.Activa)]
    [InlineData(EstadoMatricula.Retirada)]
    public async Task CambiarEstado_RepetirElEstadoActual_Ok_SinCambios_AunConAsignaturaInactiva(EstadoMatricula estado)
    {
        var a = _e.Asignatura(activa: false);
        var e = _e.Alumno(activo: false);
        _e.Almacen.AgregarMatricula(a.Id, e.Id, estado);

        var r = await _e.Matriculas().CambiarEstadoAsync(a.Id, e.Id, estado);

        Assert.Equal(TipoResultado.Ok, r.Tipo);
        Assert.Equal(estado.ToString(), r.Valor!.Estado);
    }

    [Fact]
    public async Task CambiarEstado_AsignaturaInexistente_NoEncontradoDeAsignatura()
    {
        var r = await _e.Matriculas().CambiarEstadoAsync(999_999, _e.Alumno().Id, EstadoMatricula.Retirada);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(AsignaturasService.MensajeNoEncontrada, r.Detalle);
    }

    [Theory]
    [InlineData(true)]  // el estudiante existe, pero no está matriculado
    [InlineData(false)] // estudianteId = 0
    public async Task CambiarEstado_SinMatricula_NoEncontradoDeMatricula(bool estudianteExistente)
    {
        var a = _e.Asignatura();
        var estudianteId = estudianteExistente ? _e.Alumno().Id : 0;

        var r = await _e.Matriculas().CambiarEstadoAsync(a.Id, estudianteId, EstadoMatricula.Retirada);

        Assert.Equal(TipoResultado.NoEncontrado, r.Tipo);
        Assert.Equal(MatriculasService.MensajeMatriculaNoEncontrada, r.Detalle);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(-1)]
    public async Task CambiarEstado_EstadoNoDefinido_Validacion(int valor)
    {
        var r = await _e.Matriculas().CambiarEstadoAsync(1, 1, (EstadoMatricula)valor);

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.Equal(["El estado debe ser 'Activa' o 'Retirada'."], r.Errores["Estado"]);
        Assert.Empty(_e.Almacen.Llamadas); // se valida antes de ir al repositorio
    }

    [Fact]
    public async Task Logs_SoloIds_SinDatosDelEstudiante()
    {
        var a = _e.Asignatura();
        var e = _e.Alumno("C-PRIVADO");

        await _e.Matriculas().MatricularAsync(a.Id, e.Id);
        await _e.Matriculas().CambiarEstadoAsync(a.Id, e.Id, EstadoMatricula.Retirada);
        await _e.Matriculas().MatricularAsync(a.Id, e.Id);

        Assert.Equal([2201, 2203, 2202], _e.LogMatriculas.Entradas.Select(l => l.Evento.Id));
        Assert.All(_e.LogMatriculas.Entradas, l => Assert.DoesNotContain("PRIVADO", l.Mensaje, StringComparison.OrdinalIgnoreCase));
    }
}
