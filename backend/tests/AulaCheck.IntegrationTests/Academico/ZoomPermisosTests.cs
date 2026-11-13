using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AulaCheck.Api.Validacion;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>
/// Fase 7: matriz de permisos (401/403) de los 11 endpoints de Zoom, 413 y validaciones 400 que se deciden SIN tocar
/// la base (proxies <see cref="SinBase"/>). Los 404 de un docente ajeno y el token revocado se prueban contra la base
/// en <c>ZoomConcurrenciaE2ETests</c>.
/// </summary>
public sealed class ZoomPermisosTests(SesionesSinBaseApiFactory factory) : IClassFixture<SesionesSinBaseApiFactory>
{
    private const string Lote = "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[{\"tipo\":\"ParticipantJoined\",\"idParticipante\":\"P\",\"nombreMostrado\":\"x\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00Z\"}]}";

    /// <summary>(método, ruta, cuerpo, código del Estudiante, código del Docente; 0 = pasa la autorización por rol).</summary>
    public static TheoryData<string, string, string?, string, int> Matriz()
    {
        var d = new TheoryData<string, string, string?, string, int>();
        void Fila(string metodo, string ruta, string? cuerpo, int docente)
        {
            d.Add(metodo, ruta, cuerpo, "Anonimo", 401);
            d.Add(metodo, ruta, cuerpo, "Estudiante", 403); // el Estudiante recibe 403 en TODOS
            if (docente != 0)
            {
                d.Add(metodo, ruta, cuerpo, "Docente", docente);
            }
        }

        Fila("POST", "/api/sesiones/1/reunion", null, 0);
        Fila("GET", "/api/sesiones/1/reunion", null, 0);
        Fila("GET", "/api/simulador/zoom/escenarios", null, 0);
        Fila("POST", "/api/sesiones/1/simulador/zoom/escenarios/asistencia-normal", "{}", 0);
        Fila("POST", "/api/sesiones/1/simulador/zoom/aleatorio", "{\"semilla\":1,\"participantes\":1,\"porcentajeNoIdentificados\":0,\"reconexionesMaximas\":0}", 0);
        Fila("POST", "/api/integraciones/zoom/eventos", Lote, 403); // solo Administrador
        Fila("POST", "/api/sesiones/1/participaciones/reprocesar", null, 0);
        Fila("GET", "/api/sesiones/1/participaciones", null, 0);
        Fila("GET", "/api/sesiones/1/participantes-no-identificados", null, 0);
        Fila("POST", "/api/sesiones/1/participantes-no-identificados/P/vincular", "{\"estudianteId\":1}", 0);
        Fila("GET", "/api/sesiones/1/linea-tiempo", null, 0);
        return d;
    }

    [Theory]
    [MemberData(nameof(Matriz))]
    public async Task MatrizDePermisosFase7_401y403(string metodo, string ruta, string? cuerpo, string rol, int esperado)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, metodo, ruta, GestionHttp.Token(rol), cuerpo);
        if (esperado == 401)
        {
            await Http.AssertNoAutenticadoAsync(r);
        }
        else
        {
            await Http.AssertProblemAsync(r, (HttpStatusCode)esperado, Http.DetalleProhibido);
        }
    }

    private static string Grande(int bytes)
        => "{\"proveedor\":\"ZoomSimulator\"," + new string(' ', bytes) + "\"idReunionExterna\":\"QA-R\",\"eventos\":[]}";

    [Fact]
    public async Task CuerpoMayorDe256KB_ConContentLength_413_SinTocarLaBase()
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "POST", "/api/integraciones/zoom/eventos", GestionHttp.Token("Administrador"), Grande(300 * 1024));
        var p = await Http.AssertProblemAsync(r, HttpStatusCode.RequestEntityTooLarge, "El cuerpo de la petición no puede superar 256 KB.");
        Assert.Equal(413, p.GetProperty("status").GetInt32());
    }

    /// <summary>
    /// Sin Content-Length (por bloques), el límite lo aplica el SERVIDOR con <c>IHttpMaxRequestBodySizeFeature</c>.
    /// TestServer no ofrece esa característica: el cuerpo se lee entero y la respuesta es la validación (400). Se deja
    /// fijado como comportamiento del entorno de pruebas (observación O7-1). En Kestrel no se ejecutó (no se abrieron
    /// puertos); el filtro se prueba aparte con una característica falsa (prueba siguiente).
    /// </summary>
    [Fact]
    public async Task CuerpoMayorDe256KB_SinContentLength_EnTestServer_NoHayLimiteDelServidor()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/integraciones/zoom/eventos")
        {
            Content = new ContenidoSinLongitud(Encoding.UTF8.GetBytes(Grande(300 * 1024))),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.TransferEncodingChunked = true;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", GestionHttp.Token("Administrador"));
        Assert.Null(request.Content.Headers.ContentLength);
        using var sin = await client.SendAsync(request);
        await Http.AssertProblemAsync(sin, HttpStatusCode.BadRequest, null);
    }

    /// <summary>El filtro fija el límite del servidor (256 KB) y traduce a 413 la excepción que este lanza al superarlo.</summary>
    [Fact]
    public async Task LimiteCuerpo_SinContentLength_FijaElLimiteDelServidor_YTraduceSu413()
    {
        using var scope = factory.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Response.Body = new MemoryStream();
        var limite = new LimiteFalso();
        http.Features.Set<IHttpMaxRequestBodySizeFeature>(limite);
        var accion = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var antes = new ResourceExecutingContext(accion, new List<IFilterMetadata>(), new List<IValueProviderFactory>());
        long? fijado = null;

        await new LimiteCuerpoAttribute(256 * 1024).OnResourceExecutionAsync(antes, () =>
        {
            fijado = limite.MaxRequestBodySize;
            return Task.FromResult(new ResourceExecutedContext(accion, new List<IFilterMetadata>())
            {
                Exception = new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge),
            });
        });

        Assert.Equal(256 * 1024, fijado);
        Assert.Equal(413, http.Response.StatusCode);
        http.Response.Body.Position = 0;
        Assert.Contains("256 KB", await new StreamReader(http.Response.Body).ReadToEndAsync(), StringComparison.Ordinal);
    }

    private sealed class LimiteFalso : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;

        public long? MaxRequestBodySize { get; set; } = 30_000_000;
    }

    public static TheoryData<string> LotesInvalidos() =>
    [
        "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"" + new string('r', 65) + "\",\"eventos\":[{\"tipo\":\"ParticipantJoined\",\"idParticipante\":\"P\",\"nombreMostrado\":\"x\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00Z\"}]}",
        "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[{\"tipo\":\"ParticipantJoined\",\"idParticipante\":\"" + new string('p', 65) + "\",\"nombreMostrado\":\"x\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00Z\"}]}",
        "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[{\"tipo\":\"participant_left\",\"idParticipante\":\"P\",\"nombreMostrado\":\"x\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00Z\"}]}",
        "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[{\"tipo\":\"ParticipantJoined\",\"idParticipante\":\"P\",\"nombreMostrado\":\"x\",\"email\":\"sin-arroba\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00Z\"}]}",
        "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[{\"tipo\":\"ParticipantJoined\",\"idParticipante\":\"P\",\"nombreMostrado\":\"x\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00\"}]}",
        "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[{\"tipo\":\"ParticipantJoined\",\"idParticipante\":\"P\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00Z\"}]}",
        "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[]}",
        "{\"idReunionExterna\":\"QA-R\",\"eventos\":[]}",
        "{\"proveedor\":\"" + new string('z', 31) + "\",\"idReunionExterna\":\"QA-R\",\"eventos\":[]}",
        "{",
    ];

    [Theory]
    [MemberData(nameof(LotesInvalidos))]
    public async Task IngestaGenerica_400_AntesDeTocarLaBase(string cuerpo)
    {
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "POST", "/api/integraciones/zoom/eventos", GestionHttp.Token("Administrador"), cuerpo);
        await Http.AssertProblemAsync(r, HttpStatusCode.BadRequest, null);
    }

    [Fact]
    public async Task IngestaGenerica_501Eventos_400_SinTocarLaBase()
    {
        var eventos = string.Join(",", Enumerable.Range(0, 501).Select(i => "{\"tipo\":\"ParticipantJoined\",\"idParticipante\":\"P" + i + "\",\"nombreMostrado\":\"x\",\"ocurridoEnUtc\":\"2031-01-01T00:00:00Z\"}"));
        using var client = factory.CreateClient();
        using var r = await GestionHttp.EnviarAsync(client, "POST", "/api/integraciones/zoom/eventos", GestionHttp.Token("Administrador"), "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"QA-R\",\"eventos\":[" + eventos + "]}");
        var p = await Http.AssertProblemAsync(r, HttpStatusCode.BadRequest, null);
        Assert.Contains("500", p.GetProperty("errors").ToString(), StringComparison.Ordinal);
    }
}

/// <summary>Contenido sin longitud conocida: se envía por bloques, sin cabecera Content-Length.</summary>
public sealed class ContenidoSinLongitud(byte[] datos) : HttpContent
{
    protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) => stream.WriteAsync(datos).AsTask();

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
