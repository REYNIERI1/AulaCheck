using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.Academico;

/// <summary>Utilidades HTTP de las pruebas de la gestión académica (Fase 4, parte B).</summary>
public static class GestionHttp
{
    /// <summary>Token válido para el rol indicado sobre los usuarios fijos de <see cref="DatosFalsos"/> (jti único).</summary>
    public static string? Token(string rol) => rol switch
    {
        "Administrador" => TokensDePrueba.Crear("Administrador", DatosFalsos.AdminId),
        "Docente" => TokensDePrueba.Crear("Docente", DatosFalsos.DocenteId),
        "Estudiante" => TokensDePrueba.Crear("Estudiante", DatosFalsos.EstudianteId),
        "DocenteSinFicha" => TokensDePrueba.Crear("Docente", DatosFalsos.DocenteSinFichaId),
        "Anonimo" => null,
        _ => throw new ArgumentOutOfRangeException(nameof(rol), rol, null),
    };

    /// <summary>Envía una petición con JSON (texto literal, para poder enviar cuerpos inválidos) y token opcional.</summary>
    public static Task<HttpResponseMessage> EnviarAsync(HttpClient client, string metodo, string ruta, string? token, string? json = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return client.SendAsync(request);
    }

    /// <summary>Serializa un objeto anónimo a JSON (camelCase).</summary>
    public static string Json(object valor) => JsonSerializer.Serialize(valor, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    /// <summary>Verifica un 400 de validación y que <c>errors</c> tenga la clave indicada (sin distinguir mayúsculas).</summary>
    public static async Task<JsonElement> AssertValidacionAsync(HttpResponseMessage response, string clave)
    {
        var root = await Http.AssertProblemAsync(response, System.Net.HttpStatusCode.BadRequest, null);
        var errores = root.GetProperty("errors");
        var claves = errores.EnumerateObject().Select(p => p.Name).ToList();
        Assert.True(
            claves.Any(c => string.Equals(c, clave, StringComparison.OrdinalIgnoreCase) || c.EndsWith("." + clave, StringComparison.OrdinalIgnoreCase)),
            $"Se esperaba un error para '{clave}'; claves: {string.Join(", ", claves)}");
        return root;
    }

    /// <summary>Busca en un texto JSON cualquier rastro de datos sensibles de los usuarios.</summary>
    public static void AssertSinDatosSensibles(string texto, DatosFalsos? datos = null)
    {
        Assert.DoesNotContain("passwordHash", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("selloSeguridad", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"sello", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"sst\"", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(DatosFalsos.PasswordHash, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("AQAAAA", texto, StringComparison.Ordinal); // prefijo Base64 de un hash Identity V3
        if (datos is not null)
        {
            for (var id = 1; id <= 6; id++)
            {
                Assert.DoesNotContain(datos.Buscar(id).SelloSeguridad.ToString("D"), texto, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
