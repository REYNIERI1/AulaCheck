using System.Globalization;
using System.Net;
using System.Text.Json;
using static AulaCheck.IntegrationTests.E2E.SesionesE2E;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>Estudiante [QA] matriculado en la asignatura de una sesión de Zoom de prueba.</summary>
public sealed record EstudianteZoomQa(int Id, string Cuenta, string Email);

/// <summary>Sesión [QA] con reunión simulada para las E2E de la Fase 7.</summary>
public sealed record SesionZoomQa(int SesionId, int AsignaturaId, DateTime Inicio, DateTime? Fin, int ReunionId, string IdReunion, IReadOnlyList<EstudianteZoomQa> Estudiantes);

/// <summary>Utilidades de las E2E de la Fase 7 (simulador de Zoom, ingesta y participaciones). Todo es SIMULADO.</summary>
public static class ZoomE2E
{
    public const string Proveedor = "ZoomSimulator";

    /// <summary>Crea una ficha [QA] y la matricula en la asignatura (sin usuario).</summary>
    public static async Task<EstudianteZoomQa> FichaAsync(EscenarioSesiones e, int asignaturaId, string cuenta, string? email = null)
    {
        ArgumentNullException.ThrowIfNull(e);
        email ??= cuenta.ToLowerInvariant() + "@qa.aulacheck.test";
        var ficha = await e.PedirAsync("POST", "/api/estudiantes", e.Admin, new { numeroCuenta = cuenta, nombreCompleto = "[QA] " + cuenta, emailInstitucional = email });
        Esperar(ficha, HttpStatusCode.Created);
        Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{asignaturaId}/matriculas", e.Admin, new { estudianteId = ficha.Id }), HttpStatusCode.Created);
        return new EstudianteZoomQa(ficha.Id, cuenta, email);
    }

    /// <summary>
    /// Sesión [QA] (90 min programados, semana aleatoria desde 2030) en una asignatura [QA] de docente01 con
    /// <paramref name="matriculados"/> estudiantes [QA] (orden por número de cuenta = marcador N). Se registra la
    /// reunión en Programada; después, si se pide, se inicia en <c>Inicio</c> y se finaliza en <c>Inicio + minutos</c>
    /// con el reloj falso, que queda en <c>Fin + 5 min</c> (o en <c>Inicio</c> si solo se inicia).
    /// </summary>
    public static async Task<SesionZoomQa> PrepararAsync(
        EscenarioSesiones e, RelojFalso reloj, int matriculados = 5, int minutos = 90, bool iniciar = true, bool finalizar = true,
        int? asignaturaId = null, string? idReunion = null, DateTime? inicio = null)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(reloj);
        reloj.Real();
        var a = asignaturaId ?? await e.AsignaturaAsync(e.DocenteId01);
        var sufijo = Sufijo();
        var estudiantes = new List<EstudianteZoomQa>();
        for (var i = 1; i <= matriculados; i++)
        {
            estudiantes.Add(await FichaAsync(e, a, $"QA-{sufijo}-{i}"));
        }

        var t = inicio ?? SemanaAleatoria().AddHours(14);
        var s = (await e.CrearSesionAsync(a, t, 90)).Id;
        var reunion = await e.PedirAsync("POST", $"/api/sesiones/{s}/reunion", e.Admin, idReunion is null ? null : new { idReunionExterna = idReunion });
        Esperar(reunion, HttpStatusCode.Created);
        DateTime? fin = null;
        if (iniciar)
        {
            reloj.Fijar(t);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Admin), HttpStatusCode.OK);
            if (finalizar)
            {
                fin = t.AddMinutes(minutos);
                reloj.Fijar(fin.Value);
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Admin), HttpStatusCode.OK);
                reloj.Fijar(fin.Value.AddMinutes(5));
            }
        }

        return new SesionZoomQa(s, a, t, fin, reunion.Id, reunion.Json.GetProperty("idReunionExterna").GetString()!, estudiantes);
    }

    /// <summary>Evento de un lote de la ingesta genérica.</summary>
    public static object Ev(string tipo, string idParticipante, DateTime instante, string? email = null, string nombre = "[QA] Participante")
        => new { tipo, idParticipante, nombreMostrado = nombre, email, ocurridoEnUtc = instante };

    public static object In(string id, DateTime t, string? email = null) => Ev("ParticipantJoined", id, t, email);

    public static object Out(string id, DateTime t, string? email = null) => Ev("ParticipantLeft", id, t, email);

    public static object Lote(string idReunion, params object[] eventos) => new { proveedor = Proveedor, idReunionExterna = idReunion, eventos };

    public static Task<Respuesta> IngerirAsync(EscenarioSesiones e, string idReunion, params object[] eventos)
        => e.PedirAsync("POST", "/api/integraciones/zoom/eventos", e.Admin, Lote(idReunion, eventos));

    public static Task<Respuesta> SimularEscenarioAsync(EscenarioSesiones e, int sesionId, string nombre, string modo = "Real", string? token = null)
        => e.PedirAsync("POST", $"/api/sesiones/{sesionId}/simulador/zoom/escenarios/{nombre}", token ?? e.Admin, new { modo });

    /// <summary>"recibidos|nuevos|duplicados|aceptados|rechazados|noIdentificados" de un IngestaResultadoDto.</summary>
    public static string Contadores(JsonElement r)
        => $"{r.GetProperty("recibidos").GetInt32()}|{r.GetProperty("nuevos").GetInt32()}|{r.GetProperty("duplicados").GetInt32()}|{r.GetProperty("aceptados").GetInt32()}|{r.GetProperty("rechazados").GetInt32()}|{r.GetProperty("noIdentificados").GetInt32()}";

    /// <summary>"creadas|actualizadas|eliminadas|sinCambios".</summary>
    public static string Resumen(JsonElement r)
    {
        var p = r.GetProperty("participaciones");
        return $"{p.GetProperty("creadas").GetInt32()}|{p.GetProperty("actualizadas").GetInt32()}|{p.GetProperty("eliminadas").GetInt32()}|{p.GetProperty("sinCambios").GetInt32()}";
    }

    /// <summary>"CODIGO:idParticipante:minutos" de las anomalías, separadas por coma.</summary>
    public static string Anomalias(JsonElement r, DateTime inicio)
        => string.Join(",", r.GetProperty("anomalias").EnumerateArray().Select(a =>
            $"{a.GetProperty("codigo").GetString()}:{a.GetProperty("idParticipante").GetString()}:{Minutos(a.GetProperty("ocurridoEnUtc").Utc(), inicio)}"));

    public static string Minutos(DateTime t, DateTime inicio)
        => (DateTime.SpecifyKind(t, DateTimeKind.Utc) - inicio).TotalMinutes.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Intervalos por estudiante (en el orden de la sesión) en minutos desde el inicio: "[0-90] | — | …".</summary>
    public static async Task<(string Texto, JsonElement Json)> ParticipacionesAsync(EscenarioSesiones e, SesionZoomQa s, string? token = null)
    {
        ArgumentNullException.ThrowIfNull(s);
        var r = await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/participaciones", token ?? e.Admin);
        Esperar(r, HttpStatusCode.OK);
        var porEstudiante = r.Json.EnumerateArray().ToDictionary(p => p.GetProperty("estudianteId").GetInt32());
        var texto = string.Join(" | ", s.Estudiantes.Select(est =>
            porEstudiante.TryGetValue(est.Id, out var p)
                ? string.Join(" ", p.GetProperty("intervalos").EnumerateArray().Select(i =>
                    $"[{Minutos(i.GetProperty("entradaUtc").Utc(), s.Inicio)}-{(i.GetProperty("salidaUtc").ValueKind == JsonValueKind.Null ? "null" : Minutos(i.GetProperty("salidaUtc").Utc(), s.Inicio))}]"))
                : "—"));
        return (texto, r.Json);
    }

    /// <summary>Huella de las tablas de Zoom de UNA sesión (filas y checksums), para comprobar que nada cambió.</summary>
    public static async Task<string> HuellaSesionAsync(int sesionId)
        => string.Join(";", (await AulaCheckDbE2EFixture.ConsultarAsync(
            """
            SELECT 'p' AS t, COUNT(*) AS n, CHECKSUM_AGG(BINARY_CHECKSUM(*)) AS h FROM academico.Participaciones WHERE SesionClaseId = @s
            UNION ALL SELECT 'e', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.EventosParticipante WHERE ReunionVirtualId IN (SELECT Id FROM integracion.ReunionesVirtuales WHERE SesionClaseId = @s)
            UNION ALL SELECT 'v', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM integracion.VinculosParticipante WHERE ReunionVirtualId IN (SELECT Id FROM integracion.ReunionesVirtuales WHERE SesionClaseId = @s)
            UNION ALL SELECT 'a', COUNT(*), CHECKSUM_AGG(BINARY_CHECKSUM(*)) FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s
            """,
            ("@s", sesionId))).Select(f => $"{f["t"]}:{f["n"]}:{f["h"]}"));

    public static async Task<List<long>> IdsParticipacionesAsync(int sesionId)
        => (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.Participaciones WHERE SesionClaseId = @s ORDER BY Id", ("@s", sesionId))).Select(f => (long)f["Id"]!).ToList();

    /// <summary>Eventos guardados de la reunión: "idParticipante|tipo|resultado|anomalia|estudianteId" en orden.</summary>
    public static async Task<List<string>> EventosAsync(int reunionId)
        => (await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT IdParticipanteExterno, TipoEvento, Resultado, Anomalia, EstudianteId FROM integracion.EventosParticipante WHERE ReunionVirtualId = @r ORDER BY OcurridoEnUtc, Id",
                ("@r", reunionId)))
            .Select(f => $"{f["IdParticipanteExterno"]}|{f["TipoEvento"]}|{f["Resultado"]}|{f["Anomalia"] ?? "-"}|{f["EstudianteId"]?.ToString() ?? "-"}")
            .ToList();
}

/// <summary>Lectura de instantes del JSON como UTC (sin conversiones a la hora local).</summary>
public static class JsonUtc
{
    public static DateTime Utc(this JsonElement e)
        => DateTime.Parse(e.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
}
