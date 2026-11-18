// POC aislada: receptor de webhooks de Jitsi as a Service (JaaS) + emisor de JWT + calculo de asistencia.
// Escucha SOLO en 127.0.0.1:5270. Por el tunel publico unicamente se acepta POST /webhooks/jaas, y solo si su
// firma HMAC (X-Jaas-Signature) y la cabecera Authorization son validas. Datos y cuentas FICTICIOS.
// Reutiliza MotorAsistencia (el mismo de AulaCheck). No toca ninguna base de datos ni la API de feria.
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AulaCheck.Application.Asistencia;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5270");
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 256 * 1024);
var app = builder.Build();

var labDir = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, ".."));
var selftest = Environment.GetEnvironmentVariable("POC_SELFTEST") == "1";
var dataDir = Environment.GetEnvironmentVariable("POC_DATADIR") ?? Path.Combine(labDir, selftest ? "data-selftest" : "data");
Directory.CreateDirectory(dataDir);

var cfg = Config.Cargar(labDir, selftest);
using var rsa = cfg.CrearRsa(labDir);

var roster = new List<Persona>
{
    new("doc-001", "Docente Demo (ficticio)", "docente.poc@demo.aulacheck.test", true, 0),
    new("est-001", "Ana POC Uno (ficticia)", "ana.poc@demo.aulacheck.test", false, 1),
    new("est-002", "Beto POC Dos (ficticio)", "beto.poc@demo.aulacheck.test", false, 2),
    new("est-003", "Carla POC Tres (ficticia)", "carla.poc@demo.aulacheck.test", false, 3),
};

var gate = new object();
var eventosPath = Path.Combine(dataDir, "eventos.jsonl");
var sesionPath = Path.Combine(dataDir, "sesion.json");
var vistos = new HashSet<string>();
if (File.Exists(eventosPath))
{
    foreach (var l in File.ReadLines(eventosPath))
    {
        try { vistos.Add(JsonNode.Parse(l)!["idempotencyKey"]!.GetValue<string>()); } catch { /* linea danada: se ignora */ }
    }
}

// ---------------------------------------------------------------- Compuerta: lo local solo por loopback.
app.Use(async (ctx, next) =>
{
    var viaTunel = ctx.Request.Headers.ContainsKey("CF-Connecting-IP") || ctx.Request.Headers.ContainsKey("X-Forwarded-For")
                   || ctx.Request.Headers.ContainsKey("CF-Ray");
    var esWebhook = HttpMethods.IsPost(ctx.Request.Method) && ctx.Request.Path.Equals("/webhooks/jaas");
    var loopback = ctx.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);
    if ((viaTunel && !esWebhook) || (!viaTunel && !loopback))
    {
        ctx.Response.StatusCode = 404;
        return;
    }

    if (!esWebhook && HttpMethods.IsPost(ctx.Request.Method) && ctx.Request.Headers["X-Poc"] != "1")
    {
        ctx.Response.StatusCode = 400;
        return;
    }

    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", () => Results.Ok(new { estado = "ok", modoPruebaTecnica = selftest }));

app.MapGet("/api/config", () => Results.Ok(new
{
    modoPruebaTecnica = selftest,
    appId = cfg.AppId,
    roster = roster.Select(p => new { p.Id, p.Nombre, p.Moderador }),
}));

// ---------------------------------------------------------------- Webhook publico (autenticado)
app.MapPost("/webhooks/jaas", async (HttpContext ctx) =>
{
    using var ms = new MemoryStream();
    await ctx.Request.Body.CopyToAsync(ms);
    var cuerpo = ms.ToArray();

    if (!cfg.AutorizacionValida(ctx.Request.Headers.Authorization.ToString()) ||
        !FirmaJaas.Valida(ctx.Request.Headers["X-Jaas-Signature"].ToString(), cuerpo, cfg.WebhookSecret, DateTimeOffset.UtcNow))
    {
        return Results.Unauthorized();
    }

    JsonNode? doc;
    try { doc = JsonNode.Parse(cuerpo); } catch { return Results.BadRequest(); }
    var clave = doc?["idempotencyKey"]?.GetValue<string>();
    var fqn = doc?["fqn"]?.GetValue<string>() ?? string.Empty;
    if (string.IsNullOrEmpty(clave) || !fqn.StartsWith(cfg.AppId + "/", StringComparison.OrdinalIgnoreCase))
    {
        return Results.Ok(); // autentico pero ajeno a nuestra app: se ignora (evita reintentos)
    }

    lock (gate)
    {
        if (!vistos.Add(clave))
        {
            return Results.Ok(); // duplicado
        }

        var linea = new JsonObject
        {
            ["recibidoUtc"] = DateTime.UtcNow.ToString("O"),
            ["idempotencyKey"] = clave,
            ["eventType"] = doc!["eventType"]?.DeepClone(),
            ["sessionId"] = doc["sessionId"]?.DeepClone(),
            ["fqn"] = fqn,
            ["timestamp"] = doc["timestamp"]?.DeepClone(),
            ["data"] = doc["data"]?.DeepClone(),
        };
        File.AppendAllText(eventosPath, linea.ToJsonString() + Environment.NewLine);
    }

    return Results.Ok();
});

// ---------------------------------------------------------------- Laboratorio (solo local)
app.MapPost("/api/sesion/crear", () =>
{
    var sala = $"aulacheck-poc-{DateTime.UtcNow:yyyyMMddHHmm}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant()}";
    var s = new Sesion(sala, null, null, 5, 50m);
    GuardarSesion(s);
    return Results.Ok(Estado(s));
});

app.MapPost("/api/sesion/iniciar", (ParamsIniciar? p) =>
{
    var s = CargarSesion();
    if (s is null) return Results.Conflict(new { error = "Cree primero la sala." });
    s = s with { InicioUtc = DateTime.UtcNow, FinUtc = null, ToleranciaMin = p?.ToleranciaMin ?? s.ToleranciaMin, MinimoPct = p?.MinimoPct ?? s.MinimoPct };
    GuardarSesion(s);
    return Results.Ok(Estado(s));
});

app.MapPost("/api/sesion/finalizar", () =>
{
    var s = CargarSesion();
    if (s?.InicioUtc is null) return Results.Conflict(new { error = "La clase no se ha iniciado." });
    s = s with { FinUtc = DateTime.UtcNow };
    GuardarSesion(s);
    return Results.Ok(Estado(s));
});

app.MapGet("/api/sesion", () => CargarSesion() is { } s ? Results.Ok(Estado(s)) : Results.Ok(new { sala = (string?)null }));

app.MapGet("/api/resultado", () =>
{
    var s = CargarSesion();
    if (s is null) return Results.Ok(new { sala = (string?)null });
    var eventos = LeerEventos(s.Sala);
    return Results.Ok(Calcular(s, eventos));
});

app.Run();

// ================================================================ Funciones locales
object Estado(Sesion s) => new
{
    sala = s.Sala,
    inicioUtc = s.InicioUtc,
    finUtc = s.FinUtc,
    toleranciaMin = s.ToleranciaMin,
    minimoPct = s.MinimoPct,
    modoPruebaTecnica = selftest,
    enlaces = roster.Select(p => new
    {
        p.Id,
        p.Nombre,
        p.Moderador,
        url = $"https://8x8.vc/{cfg.AppId}/{s.Sala}?jwt={Jwt.Crear(cfg, rsa, s.Sala, p)}",
    }),
};

Sesion? CargarSesion()
{
    lock (gate)
    {
        return File.Exists(sesionPath) ? JsonSerializer.Deserialize<Sesion>(File.ReadAllText(sesionPath)) : null;
    }
}

void GuardarSesion(Sesion s)
{
    lock (gate)
    {
        File.WriteAllText(sesionPath, JsonSerializer.Serialize(s));
    }
}

List<EventoCrudo> LeerEventos(string sala)
{
    var lista = new List<EventoCrudo>();
    string[] lineas;
    lock (gate)
    {
        lineas = File.Exists(eventosPath) ? File.ReadAllLines(eventosPath) : [];
    }

    foreach (var l in lineas)
    {
        var n = JsonNode.Parse(l)!;
        var fqn = n["fqn"]!.GetValue<string>();
        if (!fqn.EndsWith("/" + sala, StringComparison.OrdinalIgnoreCase)) continue;
        var d = n["data"];
        lista.Add(new EventoCrudo(
            n["eventType"]!.GetValue<string>(),
            Jwt.AUtc(n["timestamp"]!.GetValue<long>()),
            d?["id"]?.GetValue<string>() ?? string.Empty,
            d?["name"]?.GetValue<string>() ?? string.Empty,
            d?["participantId"]?.GetValue<string>() ?? d?["participantJid"]?.GetValue<string>() ?? string.Empty,
            d?["disconnectReason"]?.GetValue<string>()));
    }

    return lista.OrderBy(e => e.Utc).ToList();
}

object Calcular(Sesion s, List<EventoCrudo> eventos)
{
    var advertencias = new List<string>();
    var entradasSalidas = eventos.Where(e => e.Tipo is "PARTICIPANT_JOINED" or "PARTICIPANT_LEFT").ToList();

    // Un intervalo por participantId (una conexion): entrada = primer JOINED; salida = ultimo LEFT posterior.
    var intervalos = new List<(string UserId, string Nombre, string Pid, DateTime Entrada, DateTime? Salida, string? Motivo)>();
    foreach (var g in entradasSalidas.GroupBy(e => e.ParticipantId))
    {
        var j = g.Where(e => e.Tipo == "PARTICIPANT_JOINED").OrderBy(e => e.Utc).FirstOrDefault();
        var l = g.Where(e => e.Tipo == "PARTICIPANT_LEFT").OrderByDescending(e => e.Utc).FirstOrDefault();
        if (j is null)
        {
            advertencias.Add($"Salida sin ingreso previo (participante {Corto(g.Key)}); se ignora.");
            continue;
        }

        if (l is not null && l.Utc < j.Utc)
        {
            l = null;
        }

        intervalos.Add((j.UserId, j.Nombre, g.Key, j.Utc, l?.Utc, l?.Motivo));
    }

    var inicio = s.InicioUtc ?? intervalos.Select(i => i.Entrada).DefaultIfEmpty(DateTime.UtcNow).Min();
    var fin = s.FinUtc ?? DateTime.UtcNow;
    if (fin <= inicio) fin = inicio.AddSeconds(1);

    var porId = roster.Where(p => !p.Moderador).ToDictionary(p => p.Id, p => p);
    var motor = MotorAsistencia.Calcular(
        new ParametrosMotor(inicio, fin, s.ToleranciaMin, s.MinimoPct),
        porId.Values.Select(p => p.Numero),
        intervalos.Where(i => porId.ContainsKey(i.UserId)).Select(i => new IntervaloConexion(porId[i.UserId].Numero, i.Entrada, i.Salida)));

    var filas = motor.Filas.Select(f =>
    {
        var p = porId.Values.First(x => x.Numero == f.EstudianteId);
        return new
        {
            p.Id, p.Nombre,
            estado = f.Estado.ToString(),
            porcentaje = f.PorcentajeConexion,
            minutos = f.MinutosConectado,
            primeraEntradaUtc = f.PrimeraEntradaUtc,
            ultimaSalidaUtc = f.UltimaSalidaUtc,
            reconexiones = f.NumeroReconexiones,
            codigo = f.CodigoExplicacion,
        };
    });

    var noIdent = intervalos.Where(i => !porId.ContainsKey(i.UserId) && roster.All(r => r.Id != i.UserId))
        .Select(i => new { nombreMostrado = i.Nombre, entradaUtc = i.Entrada, salidaUtc = i.Salida }).ToList();
    if (intervalos.Any(i => i.Salida is null))
    {
        advertencias.Add("Hay conexiones sin evento de salida: el motor las cierra al fin de la clase.");
    }

    return new
    {
        sala = s.Sala,
        modoPruebaTecnica = selftest,
        ventana = new { inicioUtc = inicio, finUtc = fin, duracionMin = motor.DuracionMinutos, enCurso = s.FinUtc is null },
        reglas = new { toleranciaMin = s.ToleranciaMin, minimoPct = s.MinimoPct },
        asistencia = filas,
        docente = intervalos.Where(i => roster.Any(r => r.Moderador && r.Id == i.UserId)).Select(i => new { i.Nombre, entradaUtc = i.Entrada, salidaUtc = i.Salida }),
        noIdentificados = noIdent,
        advertencias,
        linea = entradasSalidas.Select(e => new { e.Tipo, utc = e.Utc, e.UserId, e.Nombre, motivo = e.Motivo }),
    };
}

static string Corto(string s) => s.Length <= 8 ? s : s[..8] + "...";

// ================================================================ Tipos
internal sealed record Persona(string Id, string Nombre, string Email, bool Moderador, int Numero);
internal sealed record Sesion(string Sala, DateTime? InicioUtc, DateTime? FinUtc, int ToleranciaMin, decimal MinimoPct);
internal sealed record ParamsIniciar(int? ToleranciaMin, decimal? MinimoPct);
internal sealed record EventoCrudo(string Tipo, DateTime Utc, string UserId, string Nombre, string ParticipantId, string? Motivo);

/// <summary>Configuracion local (fuera de Git). En modo de prueba tecnica usa valores efimeros y ficticios.</summary>
internal sealed class Config
{
    public string AppId { get; init; } = string.Empty;
    public string ApiKeyId { get; init; } = string.Empty;
    public string WebhookSecret { get; init; } = string.Empty;
    public string WebhookAuthorization { get; init; } = string.Empty;
    public bool Selftest { get; init; }

    public static Config Cargar(string labDir, bool selftest)
    {
        if (selftest)
        {
            return new Config
            {
                Selftest = true,
                AppId = "vpaas-magic-cookie-selftest",
                ApiKeyId = "vpaas-magic-cookie-selftest/clave-ficticia",
                WebhookSecret = Environment.GetEnvironmentVariable("POC_SELFTEST_SECRET") ?? "whsec_selftest_ficticio",
                WebhookAuthorization = "Bearer selftest-ficticio",
            };
        }

        var ruta = Path.Combine(labDir, "config.local.json");
        if (!File.Exists(ruta))
        {
            throw new InvalidOperationException("Falta poc\\jitsi\\config.local.json. Ejecute poc\\jitsi\\configurar.ps1 primero.");
        }

        var c = JsonSerializer.Deserialize<ConfigArchivo>(File.ReadAllText(ruta), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        if (string.IsNullOrWhiteSpace(c.AppId) || string.IsNullOrWhiteSpace(c.ApiKeyId) || string.IsNullOrWhiteSpace(c.WebhookSecret) || string.IsNullOrWhiteSpace(c.WebhookAuthorization))
        {
            throw new InvalidOperationException("config.local.json esta incompleto (AppId, ApiKeyId, WebhookSecret, WebhookAuthorization).");
        }

        return new Config { AppId = c.AppId.Trim(), ApiKeyId = c.ApiKeyId.Trim(), WebhookSecret = c.WebhookSecret.Trim(), WebhookAuthorization = c.WebhookAuthorization.Trim() };
    }

    public RSA CrearRsa(string labDir)
    {
        var rsa = RSA.Create(2048);
        if (!Selftest)
        {
            rsa.ImportFromPem(File.ReadAllText(Path.Combine(labDir, "secretos", "jaas-private.pem")));
        }

        return rsa;
    }

    public bool AutorizacionValida(string recibida) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(recibida ?? string.Empty), Encoding.UTF8.GetBytes(WebhookAuthorization));

    private sealed record ConfigArchivo(string AppId, string ApiKeyId, string WebhookSecret, string WebhookAuthorization);
}

/// <summary>Verificacion de X-Jaas-Signature: "t=...,v1=..." ; HMAC-SHA256 base64 de "{t}.{cuerpo}" con el secreto del endpoint.</summary>
internal static class FirmaJaas
{
    public static bool Valida(string cabecera, byte[] cuerpo, string secreto, DateTimeOffset ahora, int toleranciaSegundos = 600)
    {
        if (string.IsNullOrWhiteSpace(cabecera)) return false;
        string? t = null;
        var v1 = new List<string>();
        foreach (var parte in cabecera.Split(','))
        {
            var kv = parte.Split('=', 2);
            if (kv.Length != 2) continue;
            var k = kv[0].Trim();
            if (k == "t") t = kv[1].Trim();
            else if (k == "v1") v1.Add(kv[1].Trim());
        }

        if (t is null || v1.Count == 0 || !long.TryParse(t, out var ts)) return false;
        if (Math.Abs(ahora.ToUnixTimeSeconds() - ts) > toleranciaSegundos) return false;

        var firmado = Encoding.UTF8.GetBytes(t + ".").Concat(cuerpo).ToArray();
        var esperada = Encoding.UTF8.GetBytes(Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), firmado)));
        return v1.Any(f => CryptographicOperations.FixedTimeEquals(esperada, Encoding.UTF8.GetBytes(f)));
    }
}

internal static class Jwt
{
    public static string Crear(Config c, RSA rsa, string sala, Persona p)
    {
        var ahora = DateTimeOffset.UtcNow;
        var cab = new JsonObject { ["alg"] = "RS256", ["kid"] = c.ApiKeyId, ["typ"] = "JWT" };
        var carga = new JsonObject
        {
            ["aud"] = "jitsi",
            ["iss"] = "chat",
            ["iat"] = ahora.ToUnixTimeSeconds(),
            ["nbf"] = ahora.AddMinutes(-5).ToUnixTimeSeconds(),
            ["exp"] = ahora.AddHours(3).ToUnixTimeSeconds(),
            ["sub"] = c.AppId,
            ["room"] = sala,
            ["context"] = new JsonObject
            {
                ["user"] = new JsonObject { ["id"] = p.Id, ["name"] = p.Nombre, ["email"] = p.Email, ["moderator"] = p.Moderador ? "true" : "false" },
                ["features"] = new JsonObject { ["recording"] = "false", ["livestreaming"] = "false", ["transcription"] = "false", ["outbound-call"] = "false" },
            },
        };
        var firmando = B64(Encoding.UTF8.GetBytes(cab.ToJsonString())) + "." + B64(Encoding.UTF8.GetBytes(carga.ToJsonString()));
        var firma = rsa.SignData(Encoding.ASCII.GetBytes(firmando), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return firmando + "." + B64(firma);
    }

    /// <summary>El timestamp del sobre es un entero Unix: milisegundos si es muy grande, segundos si no.</summary>
    public static DateTime AUtc(long t) => t > 100_000_000_000L
        ? DateTimeOffset.FromUnixTimeMilliseconds(t).UtcDateTime
        : DateTimeOffset.FromUnixTimeSeconds(t).UtcDateTime;

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
