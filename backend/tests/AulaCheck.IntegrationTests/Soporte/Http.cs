using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace AulaCheck.IntegrationTests.Soporte;

/// <summary>Utilidades HTTP comunes de las pruebas.</summary>
public static class Http
{
    public const string DetalleNoAutenticado = "Se requiere un token de acceso válido.";
    public const string DetalleProhibido = "No tiene permisos para acceder a este recurso.";
    public const string DetalleCredenciales = "Credenciales inválidas.";
    public const string DetalleDemasiados = "Demasiados intentos. Intente más tarde.";

    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password, string? bearer = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { email, password }),
        };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return client.SendAsync(request);
    }

    /// <summary>Hace login y devuelve el accessToken (falla si no es 200).</summary>
    public static async Task<string> TokenAsync(HttpClient client, string email, string password)
    {
        using var response = await LoginAsync(client, email, password);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Login esperado 200, obtenido {(int)response.StatusCode}: {body}");
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("accessToken").GetString()!;
    }

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string? bearer = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> GetConAuthorizationAsync(HttpClient client, string url, string authorization)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        return client.SendAsync(request);
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    public static string[] Propiedades(JsonElement objeto)
        => objeto.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Verifica un ProblemDetails: código, content-type application/problem+json, status y detail.</summary>
    public static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode esperado, string? detail)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(esperado == response.StatusCode, $"Esperado {(int)esperado}, obtenido {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement.Clone();
        Assert.Equal((int)esperado, root.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("title").GetString()));
        if (detail is not null)
        {
            Assert.Equal(detail, root.GetProperty("detail").GetString());
        }

        // Nunca trazas internas ni detalles de validación de tokens.
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        Assert.DoesNotContain("IDX", text, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", text, StringComparison.Ordinal);
        return root;
    }

    /// <summary>401 de sesión: ProblemDetails + WWW-Authenticate: Bearer (sin error_description).</summary>
    public static async Task AssertNoAutenticadoAsync(HttpResponseMessage response)
    {
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, DetalleNoAutenticado);
        var www = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", www.Scheme);
        Assert.Null(www.Parameter);
    }

    /// <summary>Segundos enteros de Retry-After (falla si no es un entero positivo).</summary>
    public static int RetryAfterSegundos(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Retry-After", out var valores), "Falta la cabecera Retry-After.");
        var texto = Assert.Single(valores);
        Assert.Matches("^[0-9]+$", texto);
        var segundos = int.Parse(texto, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(segundos >= 1, $"Retry-After debe ser >= 1: {texto}");
        return segundos;
    }
}
