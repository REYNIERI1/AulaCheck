using System.Text.Json;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Enums;
using AulaCheck.Pruebas.Compartido;
using AulaCheck.UnitTests.Seguridad;
using Microsoft.Extensions.Options;
using static AulaCheck.UnitTests.Integraciones.Canvas;

namespace AulaCheck.UnitTests.Integraciones;

/// <summary>
/// Fase 5: <see cref="SincronizacionCanvasService"/> con puertos FALSOS en memoria. El proveedor NO es el simulador
/// (independencia del motor): se llama "ProveedorFalso" y entrega instantáneas construidas en la prueba.
/// </summary>
public sealed class SincronizacionCanvasServiceTests
{
    private const string Falso = "ProveedorFalso";

    private sealed class Entorno
    {
        public Entorno(ICanvasProvider? proveedor = null, EstadoLocalCanvas? estado = null)
        {
            Proveedor = proveedor ?? new ProveedorCanvasFalso(Falso, InstantaneaBasica());
            Lector = new LectorEstadoEnMemoria(estado ?? new Local());
            Aplicador = new AplicadorEnMemoria(Lector);
            Ejecucion.Lector = Lector; // el estado en memoria se revierte si el trabajo no se confirma
            Servicio = new SincronizacionCanvasService(Proveedor, Bitacora, Ejecucion, Lector, Aplicador,
                Options.Create(new SincronizacionCanvasOptions()), Reloj, Logs);
        }

        public ICanvasProvider Proveedor { get; }
        public BitacoraEnMemoria Bitacora { get; } = new();
        public EjecucionExclusivaEnMemoria Ejecucion { get; } = new();
        public LectorEstadoEnMemoria Lector { get; }
        public AplicadorEnMemoria Aplicador { get; }
        public RelojFalso Reloj { get; } = new(new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero));
        public LoggerCaptura<SincronizacionCanvasService> Logs { get; } = new();
        public SincronizacionCanvasService Servicio { get; }
    }

    private static InstantaneaCanvas InstantaneaBasica(string proveedor = Falso)
        => Instantanea([Curso("C-1")], [Est("U-1", "CTA-SECRETA", "secreto@x.test")], [Ins("I-1", "C-1", "U-1")], proveedor: proveedor);

    private static DetalleSincronizacionJson Detalle(RegistroSincronizacion r) => DetalleSincronizacionJson.Leer(r.Detalle);

    [Fact]
    public async Task ProveedorFalso_SinSimulador_SincronizaYRegistraElNombreDelProveedor()
    {
        var e = new Entorno();
        var r = await e.Servicio.SincronizarAsync("2026-III");

        Assert.Equal(TipoResultado.Creado, r.Tipo);
        var s = r.Valor!;
        Assert.Equal((Falso, "Academica", "2026-III", ResultadoSincronizacion.Exitosa), (s.Proveedor, s.Tipo, s.Periodo, s.Resultado));
        Assert.Equal((1, 1, 1), (s.Resumen.Cursos.Creados, s.Resumen.Estudiantes.Creados, s.Resumen.Matriculas.Creadas));
        var (plan, proveedor, _) = Assert.Single(e.Aplicador.Llamadas);
        Assert.Equal(Falso, proveedor);
        Assert.True(plan.TieneCambios);
        Assert.Equal(Falso, Assert.Single(e.Lector.Consultas).Proveedor);
        Assert.Equal(SincronizacionCanvasService.RecursoBloqueo, e.Ejecucion.UltimoRecurso);
        Assert.Equal("AulaCheck:CanvasSync", e.Ejecucion.UltimoRecurso);
        Assert.Equal(1, e.Ejecucion.Confirmadas);
        Assert.Equal(s.InicioUtc, e.Reloj.Ahora.UtcDateTime);
        Assert.NotNull(s.FinUtc);
    }

    [Fact]
    public void Application_NoReferenciaAlProyectoIntegrations()
    {
        var referencias = typeof(SincronizacionCanvasService).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Assert.DoesNotContain("AulaCheck.Integrations", referencias);
        Assert.DoesNotContain("AulaCheck.Infrastructure", referencias);
    }

    [Fact]
    public async Task Idempotencia_SegundaEjecucion_SinCambiosYSinLlamarAlAplicador()
    {
        var e = new Entorno();
        await e.Servicio.SincronizarAsync("2026-III");
        var r2 = (await e.Servicio.SincronizarAsync("2026-III")).Valor!;

        Assert.Equal(ResultadoSincronizacion.Exitosa, r2.Resultado);
        Assert.Single(e.Aplicador.Llamadas); // la segunda no tiene cambios: no se aplica nada
        Assert.Equal(new ContadoresEntidad(0, 0, 1, 0), r2.Resumen.Cursos);
        Assert.Equal(new ContadoresEntidad(0, 0, 1, 0), r2.Resumen.Estudiantes);
        Assert.Equal(new ContadoresMatriculas(0, 0, 0, 1, 0), r2.Resumen.Matriculas);
        Assert.Equal(2, e.Ejecucion.Confirmadas);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456789012345678901")]
    public async Task PeriodoInvalido_Validacion_SinBitacoraNiProveedor(string? periodo)
    {
        var e = new Entorno();
        var r = await e.Servicio.SincronizarAsync(periodo);
        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.True(r.Errores.ContainsKey("Periodo"));
        Assert.Empty(e.Bitacora.Filas);
        Assert.Empty(((ProveedorCanvasFalso)e.Proveedor).Periodos);
    }

    [Fact]
    public async Task PeriodoDe20_SeAcepta_YSeRecorta()
    {
        var p = new ProveedorCanvasFalso(Falso, (periodo, _) => Task.FromResult(InstantaneaBasica() with { Periodo = periodo }));
        var e = new Entorno(p);
        var r = await e.Servicio.SincronizarAsync(" 1234567890123456789");
        Assert.Equal(TipoResultado.Creado, r.Tipo);
        Assert.Equal("1234567890123456789", Assert.Single(p.Periodos));
    }

    [Fact]
    public async Task ErrorDeLectura_Fallida_LecturaFallida_SinPedirElBloqueo()
    {
        var p = new ProveedorCanvasFalso(Falso, (_, _) => throw new ProveedorExternoException("El archivo 'x.json' no es válido."));
        var e = new Entorno(p);
        var s = (await e.Servicio.SincronizarAsync("2026-III")).Valor!;

        Assert.Equal(ResultadoSincronizacion.Fallida, s.Resultado);
        var err = Assert.Single(s.Errores);
        Assert.Equal((CodigosSincronizacion.LecturaFallida, "Sincronizacion"), (err.Codigo, err.Entidad));
        Assert.Contains("x.json", err.Detalle, StringComparison.Ordinal);
        Assert.Equal(ResumenSincronizacion.Vacio, s.Resumen);
        Assert.Equal(0, e.Ejecucion.Solicitudes);
        Assert.Empty(e.Lector.Consultas);
        Assert.Empty(e.Aplicador.Llamadas);
    }

    [Fact]
    public async Task InstantaneaInvalida_Fallida_ConTodosLosErrores_SinPedirElBloqueo()
    {
        var e = new Entorno(new ProveedorCanvasFalso(Falso, InstantaneaBasica() with { Completa = false, Periodo = "2026-II" }));
        var s = (await e.Servicio.SincronizarAsync("2026-III")).Valor!;
        Assert.Equal(ResultadoSincronizacion.Fallida, s.Resultado);
        Assert.Equal(new[] { CodigosSincronizacion.InstantaneaIncompleta, CodigosSincronizacion.PeriodoNoCoincide }, s.Errores.Select(x => x.Codigo).ToArray());
        Assert.Equal("2026-III", s.Periodo);
        Assert.Equal(0, e.Ejecucion.Solicitudes);
        Assert.Empty(e.Aplicador.Llamadas);
    }

    [Fact]
    public async Task InstantaneaDeOtroProveedor_InstantaneaInvalida()
    {
        var e = new Entorno(new ProveedorCanvasFalso(Falso, InstantaneaBasica(proveedor: "CanvasSimulator")));
        var s = (await e.Servicio.SincronizarAsync("2026-III")).Valor!;
        Assert.Equal(CodigosSincronizacion.InstantaneaInvalida, Assert.Single(s.Errores).Codigo);
    }

    [Fact]
    public async Task BloqueoOcupado_Conflicto_YBitacoraFallidaSincronizacionEnCurso()
    {
        var e = new Entorno();
        e.Ejecucion.ForzarOcupado = true;
        var r = await e.Servicio.SincronizarAsync("2026-III");

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal(SincronizacionCanvasService.MensajeEnCurso, r.Detalle);
        var fila = Assert.Single(e.Bitacora.Filas);
        Assert.Equal(ResultadoSincronizacion.Fallida, fila.Resultado);
        Assert.NotNull(fila.FinUtc);
        Assert.Equal(CodigosSincronizacion.SincronizacionEnCurso, Assert.Single(Detalle(fila).Errores).Codigo);
        Assert.Equal("2026-III", Detalle(fila).Periodo);
        Assert.Empty(e.Aplicador.Llamadas);
    }

    [Fact]
    public async Task BitacoraEnCursoVieja_SeMarcaInterrumpida_ConservandoSuPeriodo()
    {
        var e = new Entorno();
        var vieja = e.Bitacora.Agregar(Falso, "Academica", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), ResultadoSincronizacion.EnCurso,
            new DetalleSincronizacionJson("2026-II", ResumenSincronizacion.Vacio, [], []).Serializar());
        var otroTipo = e.Bitacora.Agregar(Falso, "OtroTipo", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), ResultadoSincronizacion.EnCurso, null);

        var s = (await e.Servicio.SincronizarAsync("2026-III")).Valor!;

        Assert.Equal(ResultadoSincronizacion.Exitosa, s.Resultado);
        var fila = e.Bitacora.Buscar(vieja)!;
        Assert.Equal(ResultadoSincronizacion.Fallida, fila.Resultado);
        var d = Detalle(fila);
        Assert.Equal("2026-II", d.Periodo);
        Assert.Equal(CodigosSincronizacion.Interrumpida, Assert.Single(d.Errores).Codigo);
        Assert.StartsWith("Interrumpida", d.Errores[0].Detalle, StringComparison.Ordinal);
        Assert.Equal(ResultadoSincronizacion.EnCurso, e.Bitacora.Buscar(otroTipo)!.Resultado);
        Assert.Contains(e.Logs.Entradas, l => l.Evento.Id == 3007);
    }

    [Fact]
    public async Task EjecucionMarcadaInterrumpidaAntesDelBloqueo_Conflicto_SinAplicar()
    {
        var e = new Entorno();
        // Mientras esta espera el bloqueo, "otra" ejecución la marca como interrumpida.
        e.Ejecucion.AntesDelTrabajo = async () =>
        {
            await e.Bitacora.MarcarInterrumpidasAsync("Academica", 0, DateTime.UtcNow, _ => "{}");
        };
        var r = await e.Servicio.SincronizarAsync("2026-III");
        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Empty(e.Aplicador.Llamadas);
        Assert.Equal(1, e.Ejecucion.Revertidas);
        Assert.Equal(ResultadoSincronizacion.Fallida, Assert.Single(e.Bitacora.Filas).Resultado);
    }

    // ---------------------------------------------------------------- Regresión: cierres condicionales (backend-dev)

    [Fact]
    public async Task CierreExitosaRechazado_PorqueOtraPeticionCerroLaBitacora_SeRevierteTodo_Y409()
    {
        var e = new Entorno();
        var antes = e.Lector.Estado;
        const string DetalleOtra = """{"periodo":"OTRA","resumen":null,"errores":[],"advertencias":[]}""";
        e.Bitacora.AntesDeCerrar = (id, resultado) =>
        {
            if (resultado == ResultadoSincronizacion.Exitosa)
            {
                Assert.True(e.Bitacora.CerrarComoOtraPeticion(id, DetalleOtra));
            }

            return Task.CompletedTask;
        };

        var r = await e.Servicio.SincronizarAsync("2026-III");

        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Equal(SincronizacionCanvasService.MensajeEnCurso, r.Detalle);
        Assert.Single(e.Aplicador.Llamadas); // se aplicó dentro de la "transacción"…
        Assert.Equal((0, 1), (e.Ejecucion.Confirmadas, e.Ejecucion.Revertidas)); // …pero se revirtió
        Assert.Same(antes, e.Lector.Estado); // ningún cambio académico confirmado
        var fila = Assert.Single(e.Bitacora.Filas);
        Assert.Equal(ResultadoSincronizacion.Fallida, fila.Resultado);
        Assert.Equal(DetalleOtra, fila.Detalle); // el cierre de la otra petición no se pisa
        Assert.Equal(2, e.Bitacora.CierresRechazados); // el Exitosa y el Fallida posterior
        Assert.DoesNotContain(e.Logs.Entradas, l => l.Evento.Id is 3004 or 3008);
        Assert.Contains(e.Logs.Entradas, l => l.Evento.Id == 3003);
    }

    [Fact]
    public async Task CierreFallidaDeOtraPeticion_AntesDelBloqueo_NoSePisa()
    {
        var e = new Entorno();
        e.Ejecucion.AntesDelTrabajo = () =>
        {
            Assert.True(e.Bitacora.CerrarComoOtraPeticion(1, """{"periodo":"X","errores":[{"codigo":"INTERRUMPIDA"}]}"""));
            return Task.CompletedTask;
        };
        var r = await e.Servicio.SincronizarAsync("2026-III");
        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.Contains("INTERRUMPIDA", Assert.Single(e.Bitacora.Filas).Detalle, StringComparison.Ordinal);
        Assert.Empty(e.Aplicador.Llamadas);
    }

    [Fact]
    public async Task ReintentoTrasUnCommitConfirmado_BitacoraExitosa_201ConSuDetalle_YLog3008()
    {
        var e = new Entorno();
        e.Ejecucion.SimularReintentoTrasCommit = true;

        var r = await e.Servicio.SincronizarAsync("2026-III");

        Assert.Equal(TipoResultado.Creado, r.Tipo);
        var s = r.Valor!;
        Assert.Equal(ResultadoSincronizacion.Exitosa, s.Resultado);
        Assert.Equal((1, 1, 1), (s.Resumen.Cursos.Creados, s.Resumen.Estudiantes.Creados, s.Resumen.Matriculas.Creadas)); // el detalle del intento confirmado
        Assert.Single(e.Aplicador.Llamadas); // el reintento no vuelve a aplicar
        Assert.Equal((1, 1), (e.Ejecucion.Confirmadas, e.Ejecucion.Revertidas));
        Assert.Contains(e.Logs.Entradas, l => l.Evento.Id == 3008);
        Assert.DoesNotContain(e.Logs.Entradas, l => l.Evento.Id == 3003);
        Assert.Equal(ResultadoSincronizacion.Exitosa, Assert.Single(e.Bitacora.Filas).Resultado);
    }

    [Fact]
    public async Task BloqueoObtenido_ValorNulo_BitacoraFallida_409_SinLog3008()
    {
        var e = new Entorno();
        e.Ejecucion.AntesDelTrabajo = async () => await e.Bitacora.MarcarInterrumpidasAsync("Academica", 0, DateTime.UtcNow, _ => "{}");
        var r = await e.Servicio.SincronizarAsync("2026-III");
        Assert.Equal(TipoResultado.Conflicto, r.Tipo);
        Assert.DoesNotContain(e.Logs.Entradas, l => l.Evento.Id == 3008);
    }

    [Fact]
    public async Task Invariante_NuncaHayCambiosConfirmadosConUnaBitacoraQueNoSeaExitosa()
    {
        // Recorre los caminos de fallo: en todos, si el estado cambió, la bitácora es Exitosa; si no, el estado no cambió.
        var caminos = new List<Action<Entorno>>
        {
            _ => { },
            x => x.Aplicador.Excepcion = new ConflictoConcurrenteException(),
            x => x.Aplicador.Excepcion = new InvalidOperationException("x"),
            x => x.Ejecucion.ForzarOcupado = true,
            x => x.Bitacora.AntesDeCerrar = (id, res) =>
            {
                if (res == ResultadoSincronizacion.Exitosa)
                {
                    x.Bitacora.CerrarComoOtraPeticion(id, "{}");
                }

                return Task.CompletedTask;
            },
            x => x.Ejecucion.SimularReintentoTrasCommit = true,
        };

        foreach (var preparar in caminos)
        {
            var e = new Entorno();
            preparar(e);
            var antes = e.Lector.Estado;
            await e.Servicio.SincronizarAsync("2026-III");
            var fila = Assert.Single(e.Bitacora.Filas);
            Assert.NotEqual(ResultadoSincronizacion.EnCurso, fila.Resultado);
            Assert.Equal(fila.Resultado == ResultadoSincronizacion.Exitosa, !ReferenceEquals(antes, e.Lector.Estado));
        }
    }

    [Fact]
    public async Task ConflictoConcurrente_Fallida_ConflictoConcurrente()
    {
        var e = new Entorno();
        e.Aplicador.Excepcion = new ConflictoConcurrenteException();
        var s = (await e.Servicio.SincronizarAsync("2026-III")).Valor!;
        Assert.Equal(ResultadoSincronizacion.Fallida, s.Resultado);
        Assert.Equal(CodigosSincronizacion.ConflictoConcurrente, Assert.Single(s.Errores).Codigo);
        Assert.Equal(ResumenSincronizacion.Vacio, s.Resumen);
        Assert.Equal(1, e.Ejecucion.Revertidas);
        Assert.Contains(e.Logs.Entradas, l => l.Evento.Id == 3005);
    }

    [Fact]
    public async Task ErrorInesperado_Fallida_SinFiltrarElMensaje()
    {
        var e = new Entorno();
        e.Aplicador.Excepcion = new InvalidOperationException("Valor duplicado secreto@x.test CTA-SECRETA");
        var s = (await e.Servicio.SincronizarAsync("2026-III")).Valor!;

        Assert.Equal(ResultadoSincronizacion.Fallida, s.Resultado);
        var err = Assert.Single(s.Errores);
        Assert.Equal(CodigosSincronizacion.ErrorInesperado, err.Codigo);
        var json = e.Bitacora.Filas.Single().Detalle!;
        Assert.DoesNotContain("secreto", json, StringComparison.Ordinal);
        Assert.DoesNotContain("CTA-SECRETA", json, StringComparison.Ordinal);
        var log = Assert.Single(e.Logs.Entradas, l => l.Evento.Id == 3006);
        Assert.Contains("InvalidOperationException", log.Mensaje, StringComparison.Ordinal);
        Assert.All(e.Logs.Entradas, l =>
        {
            Assert.DoesNotContain("secreto", l.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("CTA-SECRETA", l.Mensaje, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Cancelacion_CierraFallidaCancelada_YRelanza()
    {
        using var cts = new CancellationTokenSource();
        var p = new ProveedorCanvasFalso(Falso, async (_, ct) =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return InstantaneaBasica();
        });
        var e = new Entorno(p);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => e.Servicio.SincronizarAsync("2026-III", cts.Token));
        var fila = Assert.Single(e.Bitacora.Filas);
        Assert.Equal(ResultadoSincronizacion.Fallida, fila.Resultado);
        Assert.Equal(CodigosSincronizacion.Cancelada, Assert.Single(Detalle(fila).Errores).Codigo);
    }

    [Fact]
    public async Task Logs_SoloIdsYContadores_SinCorreosNiCuentas()
    {
        var e = new Entorno();
        await e.Servicio.SincronizarAsync("2026-III");
        Assert.Contains(e.Logs.Entradas, l => l.Evento.Id == 3001);
        Assert.Contains(e.Logs.Entradas, l => l.Evento.Id == 3004);
        Assert.All(e.Logs.Entradas, l =>
        {
            Assert.DoesNotContain("@", l.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("CTA-SECRETA", l.Mensaje, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task DetalleJson_TieneLaFormaDelContrato()
    {
        var e = new Entorno();
        await e.Servicio.SincronizarAsync("2026-III");
        using var doc = JsonDocument.Parse(e.Bitacora.Filas.Single().Detalle!);
        var raiz = doc.RootElement;
        Assert.Equal(new[] { "advertencias", "errores", "periodo", "resumen" }, raiz.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("2026-III", raiz.GetProperty("periodo").GetString());
        Assert.Equal(1, raiz.GetProperty("resumen").GetProperty("matriculas").GetProperty("creadas").GetInt32());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no es json")]
    [InlineData("""{"periodo":"X"}""")]
    [InlineData("""{"resumen":{"cursos":null}}""")]
    public void DetalleJson_Leer_NuncaLanza(string? json)
    {
        var d = DetalleSincronizacionJson.Leer(json);
        Assert.NotNull(d.Resumen.Cursos);
        Assert.NotNull(d.Resumen.Matriculas);
        Assert.NotNull(d.Errores);
    }

    [Fact]
    public async Task ConsultaSincronizaciones_OrdenYPaginacion_Y404()
    {
        var bitacora = new BitacoraEnMemoria();
        var t = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var a = bitacora.Agregar(Falso, "Academica", t, ResultadoSincronizacion.Exitosa, null);
        var b = bitacora.Agregar(Falso, "Academica", t, ResultadoSincronizacion.Exitosa, null);
        var c = bitacora.Agregar(Falso, "Academica", t.AddDays(-1), ResultadoSincronizacion.Fallida, null);
        bitacora.Agregar(Falso, "OtroTipo", t.AddDays(1), ResultadoSincronizacion.Fallida, null);
        var consulta = new ConsultaSincronizacionesService(bitacora);

        var p = await consulta.ListarAsync(1, 10);
        Assert.Equal(new[] { b, a, c }, p.Items.Select(x => x.Id));
        Assert.Equal(3, p.Total);
        Assert.All(p.Items, x => Assert.Equal(DateTimeKind.Utc, x.InicioUtc.Kind));
        Assert.Equal(new[] { a }, (await consulta.ListarAsync(2, 1)).Items.Select(x => x.Id));
        Assert.Equal(TipoResultado.NoEncontrado, (await consulta.ObtenerAsync(999)).Tipo);
        Assert.Equal(TipoResultado.NoEncontrado, (await consulta.ObtenerAsync(0)).Tipo);
        Assert.Equal(TipoResultado.NoEncontrado, (await consulta.ObtenerAsync(4)).Tipo); // otro tipo
        Assert.Equal(TipoResultado.Ok, (await consulta.ObtenerAsync(a)).Tipo);
    }
}
