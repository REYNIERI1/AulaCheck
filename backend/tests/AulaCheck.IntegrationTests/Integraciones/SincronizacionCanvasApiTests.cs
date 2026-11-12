using System.Net;
using System.Text.Json;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Integraciones;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using AulaCheck.IntegrationTests.Academico;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.IntegrationTests.Integraciones;

/// <summary>
/// Fase 5: endpoints <c>/api/integraciones/canvas/sincronizaciones</c> con la API en memoria y puertos FALSOS (sin
/// base de datos). Permisos, validación, 201/Location, 404, 409, forma del JSON y ausencia de datos personales en las
/// respuestas y en los logs (criterio D-B1, todos los niveles).
/// </summary>
public sealed class SincronizacionCanvasApiTests
{
    private const string Ruta = "/api/integraciones/canvas/sincronizaciones";
    private const string CuerpoValido = """{"periodo":"2026-III"}""";

    private static async Task<(HttpStatusCode Codigo, string Texto, HttpResponseMessage R)> EnviarAsync(CanvasFakeApiFactory f, string metodo, string ruta, string? rol, string? json = null)
    {
        using var client = f.CreateClient();
        var r = await GestionHttp.EnviarAsync(client, metodo, ruta, rol is null ? null : GestionHttp.Token(rol), json);
        return (r.StatusCode, await r.Content.ReadAsStringAsync(), r);
    }

    /// <summary>Correos y números de cuenta de la instantánea del simulador (no deben aparecer nunca).</summary>
    private static IEnumerable<string> DatosPersonales()
        => CanvasFakeApiFactory.Instantanea.Estudiantes.SelectMany(e => new[] { e.EmailInstitucional, e.NumeroCuenta })
            .Concat(CanvasFakeApiFactory.Instantanea.Cursos.Select(c => c.EmailDocente))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    private static void SinDatosPersonales(string texto)
    {
        Assert.DoesNotContain("@", texto, StringComparison.Ordinal);
        foreach (var dato in DatosPersonales())
        {
            Assert.DoesNotContain(dato, texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task FakeFactory_NingunPuertoDeSincronizacionEsDeInfrastructure()
    {
        await using var f = new CanvasFakeApiFactory();
        using var scope = f.Services.CreateScope();
        var tipos = new object[]
        {
            scope.ServiceProvider.GetRequiredService<IBitacoraSincronizaciones>(),
            scope.ServiceProvider.GetRequiredService<IEjecucionExclusiva>(),
            scope.ServiceProvider.GetRequiredService<ILectorEstadoLocalCanvas>(),
            scope.ServiceProvider.GetRequiredService<IAplicadorSincronizacionCanvas>(),
        };
        Assert.All(tipos, t => Assert.NotEqual(typeof(AulaCheckDbContext).Assembly, t.GetType().Assembly));
    }

    public static TheoryData<string, string, string?, int> Matriz()
    {
        var d = new TheoryData<string, string, string?, int>();
        foreach (var (metodo, ruta, admin) in new[] { ("POST", Ruta, 201), ("GET", Ruta, 200), ("GET", Ruta + "/{id}", 200) })
        {
            d.Add(metodo, ruta, null, 401);
            d.Add(metodo, ruta, "Estudiante", 403);
            d.Add(metodo, ruta, "Docente", 403);
            d.Add(metodo, ruta, "Administrador", admin);
        }

        return d;
    }

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task MatrizDePermisos(string metodo, string plantilla, string? rol, int esperado)
    {
        await using var f = new CanvasFakeApiFactory();
        var existente = f.Bitacora.Agregar("CanvasSimulator", "Academica", DateTime.UtcNow.AddHours(-1), ResultadoSincronizacion.Exitosa, null, DateTime.UtcNow);
        var ruta = plantilla.Replace("{id}", existente.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

        var (codigo, texto, r) = await EnviarAsync(f, metodo, ruta, rol, metodo == "POST" ? CuerpoValido : null);
        using (r)
        {
            Assert.True(esperado == (int)codigo, $"{metodo} {ruta} como {rol ?? "anónimo"}: {(int)codigo} {texto}");
            if (esperado is 401 or 403)
            {
                await Http.AssertProblemAsync(r, (HttpStatusCode)esperado, esperado == 401 ? Http.DetalleNoAutenticado : Http.DetalleProhibido);
                Assert.Single(f.Bitacora.Filas); // no se registró ninguna ejecución
                Assert.Empty(f.Aplicador.Llamadas);
            }
        }
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"periodo":null}""")]
    [InlineData("""{"periodo":""}""")]
    [InlineData("""{"periodo":"   "}""")]
    [InlineData("""{"periodo":"123456789012345678901"}""")]
    public async Task Post_PeriodoInvalido_400_SinRegistrar(string json)
    {
        await using var f = new CanvasFakeApiFactory();
        var (_, _, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", json);
        using (r)
        {
            await GestionHttp.AssertValidacionAsync(r, "Periodo");
        }

        Assert.Empty(f.Bitacora.Filas);
    }

    [Theory]
    [InlineData("""{"periodo":2026}""")]
    [InlineData("""{"periodo":""")]
    [InlineData("")]
    public async Task Post_CuerpoMalFormado_400(string json)
    {
        await using var f = new CanvasFakeApiFactory();
        var (codigo, texto, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", json);
        r.Dispose();
        Assert.True(codigo == HttpStatusCode.BadRequest, $"{(int)codigo} {texto}");
        Assert.Empty(f.Bitacora.Filas);
    }

    [Theory]
    [InlineData("?pagina=0")]
    [InlineData("?pagina=-1")]
    [InlineData("?tamano=0")]
    [InlineData("?tamano=101")]
    [InlineData("?pagina=abc")]
    [InlineData("?tamano=1.5")]
    public async Task Get_PaginadoInvalido_400(string query)
    {
        await using var f = new CanvasFakeApiFactory();
        var (codigo, texto, r) = await EnviarAsync(f, "GET", Ruta + query, "Administrador");
        r.Dispose();
        Assert.True(codigo == HttpStatusCode.BadRequest, $"{query}: {(int)codigo} {texto}");
    }

    [Theory]
    [InlineData("/999999")]
    [InlineData("/0")]
    [InlineData("/-1")]
    [InlineData("/abc")]
    public async Task Get_IdInexistenteONoNumerico_404(string sufijo)
    {
        await using var f = new CanvasFakeApiFactory();
        var (codigo, _, r) = await EnviarAsync(f, "GET", Ruta + sufijo, "Administrador");
        r.Dispose();
        Assert.Equal(HttpStatusCode.NotFound, codigo);
    }

    [Fact]
    public async Task Get_IdDeOtroTipo_404()
    {
        await using var f = new CanvasFakeApiFactory();
        var id = f.Bitacora.Agregar("CanvasSimulator", "OtroTipo", DateTime.UtcNow, ResultadoSincronizacion.Exitosa, null);
        var (codigo, _, r) = await EnviarAsync(f, "GET", $"{Ruta}/{id}", "Administrador");
        r.Dispose();
        Assert.Equal(HttpStatusCode.NotFound, codigo);
    }

    [Fact]
    public async Task Post_201_ConLocation_FormaDelContrato_YResumenDelReadme_SinDatosPersonales()
    {
        await using var f = new CanvasFakeApiFactory();
        var (codigo, texto, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido);
        using (r)
        {
            Assert.True(codigo == HttpStatusCode.Created, texto);
            Assert.Equal("application/json", r.Content.Headers.ContentType?.MediaType);
            using var doc = JsonDocument.Parse(texto);
            var s = doc.RootElement;
            var id = s.GetProperty("id").GetInt32();
            Assert.Equal($"{Ruta}/{id}", r.Headers.Location!.AbsolutePath);
            Assert.Equal(new[] { "advertencias", "errores", "finUtc", "id", "inicioUtc", "periodo", "proveedor", "resultado", "resumen", "tipo" }, Http.Propiedades(s));
            Assert.Equal(("CanvasSimulator", "Academica", "2026-III", "Exitosa"),
                (s.GetProperty("proveedor").GetString(), s.GetProperty("tipo").GetString(), s.GetProperty("periodo").GetString(), s.GetProperty("resultado").GetString()));
            var resumen = s.GetProperty("resumen");
            Assert.Equal(new[] { "creados", "omitidos", "sinCambios", "vinculados" }, Http.Propiedades(resumen.GetProperty("cursos")));
            Assert.Equal(new[] { "creadas", "omitidas", "reactivadas", "retiradas", "sinCambios" }, Http.Propiedades(resumen.GetProperty("matriculas")));
            Assert.Equal("1|0|3|1", Contadores(resumen.GetProperty("cursos")));
            Assert.Equal("5|0|10|0", Contadores(resumen.GetProperty("estudiantes")));
            Assert.Equal("11|0|0|23|2", Contadores(resumen.GetProperty("matriculas")));
            var error = Assert.Single(s.GetProperty("errores").EnumerateArray());
            Assert.Equal(new[] { "codigo", "detalle", "entidad", "idExterno" }, Http.Propiedades(error));
            Assert.Equal(("DOCENTE_NO_ENCONTRADO", "Curso", "SIM-CANVAS-COURSE-1005"),
                (error.GetProperty("codigo").GetString(), error.GetProperty("entidad").GetString(), error.GetProperty("idExterno").GetString()));
            var adv = Assert.Single(s.GetProperty("advertencias").EnumerateArray());
            Assert.Equal(("DIFERENCIA_DATOS", "SIM-CANVAS-USER-2010"), (adv.GetProperty("codigo").GetString(), adv.GetProperty("idExterno").GetString()));
            SinDatosPersonales(texto);

            // La Location apunta a la misma ejecución.
            var (c2, t2, r2) = await EnviarAsync(f, "GET", r.Headers.Location!.AbsolutePath, "Administrador");
            r2.Dispose();
            Assert.Equal(HttpStatusCode.OK, c2);
            using var doc2 = JsonDocument.Parse(t2);
            Assert.Equal(id, doc2.RootElement.GetProperty("id").GetInt32());
            Assert.Equal("1|0|3|1", Contadores(doc2.RootElement.GetProperty("resumen").GetProperty("cursos")));
        }
    }

    private static string Contadores(JsonElement e)
        => e.TryGetProperty("creadas", out var creadas)
            ? $"{creadas.GetInt32()}|{e.GetProperty("reactivadas").GetInt32()}|{e.GetProperty("retiradas").GetInt32()}|{e.GetProperty("sinCambios").GetInt32()}|{e.GetProperty("omitidas").GetInt32()}"
            : $"{e.GetProperty("creados").GetInt32()}|{e.GetProperty("vinculados").GetInt32()}|{e.GetProperty("sinCambios").GetInt32()}|{e.GetProperty("omitidos").GetInt32()}";

    [Fact]
    public async Task Idempotencia_PorHttp_SegundaYTerceraTodoSinCambios()
    {
        await using var f = new CanvasFakeApiFactory();
        (await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido)).R.Dispose();
        var estado = f.Lector.Estado;
        for (var vez = 2; vez <= 3; vez++)
        {
            var (codigo, texto, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido);
            r.Dispose();
            Assert.Equal(HttpStatusCode.Created, codigo);
            using var doc = JsonDocument.Parse(texto);
            var resumen = doc.RootElement.GetProperty("resumen");
            Assert.Equal("Exitosa", doc.RootElement.GetProperty("resultado").GetString());
            Assert.Equal("0|0|4|1", Contadores(resumen.GetProperty("cursos")));
            Assert.Equal("0|0|15|0", Contadores(resumen.GetProperty("estudiantes")));
            Assert.Equal("0|0|0|34|2", Contadores(resumen.GetProperty("matriculas")));
        }

        Assert.Same(estado, f.Lector.Estado); // el aplicador no se volvió a llamar
        Assert.Single(f.Aplicador.Llamadas);
    }

    [Fact]
    public async Task Post_BloqueoOcupado_409_YQuedaRegistradaComoFallida()
    {
        await using var f = new CanvasFakeApiFactory();
        f.Ejecucion.ForzarOcupado = true;
        var (_, _, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido);
        using (r)
        {
            await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, SincronizacionCanvasService.MensajeEnCurso);
        }

        var fila = Assert.Single(f.Bitacora.Filas);
        Assert.Equal(ResultadoSincronizacion.Fallida, fila.Resultado);
        Assert.Contains("SINCRONIZACION_EN_CURSO", fila.Detalle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Post_CierreExitosaRechazado_409_SinCambiosConfirmados()
    {
        await using var f = new CanvasFakeApiFactory();
        var antes = f.Lector.Estado;
        f.Bitacora.AntesDeCerrar = (id, resultado) =>
        {
            if (resultado == ResultadoSincronizacion.Exitosa)
            {
                f.Bitacora.CerrarComoOtraPeticion(id, """{"periodo":"2026-III","errores":[{"codigo":"INTERRUMPIDA"}]}""");
            }

            return Task.CompletedTask;
        };
        var (_, _, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido);
        using (r)
        {
            await Http.AssertProblemAsync(r, HttpStatusCode.Conflict, SincronizacionCanvasService.MensajeEnCurso);
        }

        Assert.Same(antes, f.Lector.Estado);
        Assert.Equal(ResultadoSincronizacion.Fallida, Assert.Single(f.Bitacora.Filas).Resultado);
    }

    [Fact]
    public async Task Post_ReintentoTrasCommit_201ConElDetalleExitosa()
    {
        await using var f = new CanvasFakeApiFactory();
        f.Ejecucion.SimularReintentoTrasCommit = true;
        var (codigo, texto, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido);
        using (r)
        {
            Assert.True(codigo == HttpStatusCode.Created, texto);
            var id = JsonDocument.Parse(texto).RootElement.GetProperty("id").GetInt32();
            Assert.Equal($"{Ruta}/{id}", r.Headers.Location!.AbsolutePath);
        }

        using var doc = JsonDocument.Parse(texto);
        Assert.Equal("Exitosa", doc.RootElement.GetProperty("resultado").GetString());
        Assert.Equal("11|0|0|23|2", Contadores(doc.RootElement.GetProperty("resumen").GetProperty("matriculas")));
        Assert.Contains(f.Logs.Entradas, l => l.EventoId == 3008);
    }

    [Fact]
    public async Task Post_ConcurrentesEnMemoria_UnaAplica_ElRestoNunca500()
    {
        await using var f = new CanvasFakeApiFactory();
        var liberar = new TaskCompletionSource();
        f.Ejecucion.AntesDelTrabajo = () => liberar.Task.WaitAsync(TimeSpan.FromSeconds(30));
        using var client = f.CreateClient();
        var token = GestionHttp.Token("Administrador");
        var tareas = Enumerable.Range(0, 8).Select(_ => GestionHttp.EnviarAsync(client, "POST", Ruta, token, CuerpoValido)).ToList();
        while (Volatile.Read(ref f.Ejecucion.Solicitudes) < 8)
        {
            await Task.Delay(20);
        }

        liberar.SetResult();
        var respuestas = await Task.WhenAll(tareas);
        var codigos = respuestas.Select(x => (int)x.StatusCode).ToList();
        foreach (var x in respuestas)
        {
            x.Dispose();
        }

        Assert.Equal(1, codigos.Count(c => c == 201));
        Assert.Equal(7, codigos.Count(c => c == 409));
        Assert.Single(f.Aplicador.Llamadas);
        Assert.DoesNotContain(f.Bitacora.Filas, x => x.Resultado == ResultadoSincronizacion.EnCurso);
        Assert.Equal(1, f.Bitacora.Filas.Count(x => x.Resultado == ResultadoSincronizacion.Exitosa));
    }

    [Fact]
    public async Task Get_Listado_MasRecienteAntes_YPaginado()
    {
        await using var f = new CanvasFakeApiFactory();
        var t = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var a = f.Bitacora.Agregar("CanvasSimulator", "Academica", t, ResultadoSincronizacion.Exitosa, null, t);
        var b = f.Bitacora.Agregar("CanvasSimulator", "Academica", t.AddDays(1), ResultadoSincronizacion.Fallida, null, t.AddDays(1));
        var c = f.Bitacora.Agregar("CanvasSimulator", "Academica", t.AddDays(1), ResultadoSincronizacion.EnCurso, null);

        var (codigo, texto, r) = await EnviarAsync(f, "GET", Ruta + "?pagina=1&tamano=2", "Administrador");
        r.Dispose();
        Assert.Equal(HttpStatusCode.OK, codigo);
        using var doc = JsonDocument.Parse(texto);
        Assert.Equal(new[] { c, b }, doc.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));
        Assert.Equal(3, doc.RootElement.GetProperty("total").GetInt32());
        Assert.Equal("EnCurso", doc.RootElement.GetProperty("items")[0].GetProperty("resultado").GetString());
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("items")[0].GetProperty("finUtc").ValueKind);

        var (_, texto2, r2) = await EnviarAsync(f, "GET", Ruta + "?pagina=2&tamano=2", "Administrador");
        r2.Dispose();
        using var doc2 = JsonDocument.Parse(texto2);
        Assert.Equal(a, Assert.Single(doc2.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Logs_TodosLosNiveles_SinCorreosNiNumerosDeCuenta()
    {
        await using var f = new CanvasFakeApiFactory();
        (await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido)).R.Dispose();
        (await EnviarAsync(f, "POST", Ruta, "Administrador", CuerpoValido)).R.Dispose();
        (await EnviarAsync(f, "GET", Ruta, "Administrador")).R.Dispose();

        Assert.Contains(f.Logs.Entradas, l => l.EventoId == 3001);
        Assert.Contains(f.Logs.Entradas, l => l.EventoId == 3004);
        foreach (var l in f.Logs.Entradas)
        {
            foreach (var dato in DatosPersonales())
            {
                Assert.False(l.TextoCompleto.Contains(dato, StringComparison.OrdinalIgnoreCase), $"[{l.Categoria}/{l.EventoId}] contiene un dato personal: {l.Mensaje}");
            }
        }
    }

    [Fact]
    public async Task Logs_ConFalloDeLectura_SinRutasAbsolutas()
    {
        await using var f = new CanvasFakeApiFactory();
        var (codigo, texto, r) = await EnviarAsync(f, "POST", Ruta, "Administrador", """{"periodo":"..-x"}""");
        r.Dispose();
        Assert.Equal(HttpStatusCode.Created, codigo);
        Assert.Contains("LECTURA_FALLIDA", texto, StringComparison.Ordinal);
        Assert.Contains("Fallida", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(":\\\\", texto, StringComparison.Ordinal);
        Assert.All(f.Logs.Entradas, l => Assert.DoesNotContain(AppContext.BaseDirectory, l.TextoCompleto, StringComparison.OrdinalIgnoreCase));
    }
}
