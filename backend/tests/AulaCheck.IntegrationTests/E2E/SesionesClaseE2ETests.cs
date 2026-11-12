using System.Globalization;
using System.Net;
using System.Text.Json;
using AulaCheck.Domain.Enums;
using static AulaCheck.IntegrationTests.E2E.SesionesE2E;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Fase 6, end to end contra AulaCheckDB: creación, consulta, filtros, edición, cancelación, inicio y finalización,
/// matriz de transiciones, permisos y acceso ajeno, recurrencia, conflictos de horario, parámetros, auditoría,
/// persistencia y compatibilidad con los datos de CanvasSimulator.
/// REGLAS: las sesiones se crean con marca [QA] y fechas desde 2030 (semana aleatoria por prueba), en asignaturas
/// [QA] (sección QA) de docente01/docente02, salvo la prueba de compatibilidad, que crea sesiones [QA] en DEMO-IS1. Las
/// 2 sesiones demo y los datos de CanvasSimulator nunca se modifican. Cada prueba limpia con la línea base dinámica
/// (AuditoriaSesiones → SesionesClase → datos académicos [QA] → usuarios temporales) y verifica la huella.
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class SesionesClaseE2ETests(AulaCheckDbE2EFixture fixture, SesionesE2EContexto ctx) : IClassFixture<SesionesE2EContexto>
{
    private readonly AulaCheckDbE2EFixture _fixture = fixture;

    private RelojFalso Reloj => ctx.Reloj;

    private async Task<EscenarioSesiones> EscenarioAsync()
    {
        Assert.NotNull(_fixture);
        Reloj.Real();
        return await EscenarioSesiones.CrearAsync(ctx.Factory);
    }

    private static string J(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "Z";

    private static DateOnly F(DateTime d) => DateOnly.FromDateTime(d);

    private static string[] Claves(JsonElement e) => e.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();

    private static JsonElement Parse(string texto)
    {
        using var doc = JsonDocument.Parse(texto);
        return doc.RootElement.Clone();
    }

    private static async Task<List<Dictionary<string, object?>>> AuditoriaAsync(int sesionId)
        => await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id, Accion, UsuarioId, FechaUtc, Detalle FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s ORDER BY Id", ("@s", sesionId));

    private static void SinDatosSensibles(string texto)
    {
        Assert.DoesNotContain("@", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("AQAAAA", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJ", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DEMO-0", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("DEMO-1", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("QA-", texto.Replace("\"codigo\":\"QA-", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    // =====================================================================================================
    // 1. Creación y consulta
    // =====================================================================================================

    [Fact]
    public async Task Crear_201_LocationDtoExactoPersistenciaYAuditoria()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var inicio = semana.AddHours(14);

        var antes = DateTime.UtcNow.AddSeconds(-1);
        var r = await e.CrearSesionAsync(a, inicio, 90, titulo: "  [QA] Clase 1  ");
        var despues = DateTime.UtcNow.AddSeconds(1);

        Assert.Equal($"/api/sesiones/{r.Id}", r.Location!.AbsolutePath);
        Assert.Equal(["asignatura", "estado", "finProgramadoUtc", "finRealUtc", "id", "inicioProgramadoUtc", "inicioRealUtc", "parametrosPersonalizados", "porcentajeMinimo", "serieId", "titulo", "toleranciaMinutos"], Claves(r.Json));
        Assert.Equal(["codigo", "id", "nombre", "periodo", "seccion"], Claves(r.Json.GetProperty("asignatura")));
        Assert.Equal(a, r.Json.GetProperty("asignatura").GetProperty("id").GetInt32());
        Assert.Equal("QA", r.Json.GetProperty("asignatura").GetProperty("seccion").GetString());
        Assert.Equal("[QA] Clase 1", r.Json.GetProperty("titulo").GetString()); // recortado
        Assert.Equal(J(inicio), r.Json.GetProperty("inicioProgramadoUtc").GetString());
        Assert.Equal(J(inicio.AddMinutes(90)), r.Json.GetProperty("finProgramadoUtc").GetString());
        Assert.Equal(JsonValueKind.Null, r.Json.GetProperty("inicioRealUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, r.Json.GetProperty("finRealUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, r.Json.GetProperty("serieId").ValueKind);
        Assert.Equal("Programada", r.Json.GetProperty("estado").GetString());
        Assert.Equal(10, r.Json.GetProperty("toleranciaMinutos").GetInt32());
        Assert.Equal(75m, r.Json.GetProperty("porcentajeMinimo").GetDecimal());
        Assert.False(r.Json.GetProperty("parametrosPersonalizados").GetBoolean());

        // La Location funciona y devuelve lo mismo.
        var get = await e.PedirAsync("GET", r.Location.AbsolutePath, e.Admin);
        Esperar(get, HttpStatusCode.OK);
        Assert.Equal(r.Texto, get.Texto);

        // En la base.
        var fila = await FilaSesionAsync(r.Id);
        Assert.Equal((a, "[QA] Clase 1", inicio, inicio.AddMinutes(90), "Programada", 10, 75m, false), ((int)fila["AsignaturaId"]!, (string)fila["Titulo"]!, (DateTime)fila["InicioProgramadoUtc"]!, (DateTime)fila["FinProgramadoUtc"]!, (string)fila["Estado"]!, (int)fila["ToleranciaMinutos"]!, (decimal)fila["PorcentajeMinimo"]!, (bool)fila["ParametrosPersonalizados"]!));
        Assert.Null(fila["SerieId"]);
        Assert.Null(fila["InicioRealUtc"]);

        // Una entrada Creada con usuario, sesión, fecha UTC del servidor y detalle de valores iniciales.
        var aud = Assert.Single(await AuditoriaAsync(r.Id));
        Assert.Equal("Creada", aud["Accion"]);
        Assert.Equal(e.AdminId, aud["UsuarioId"]);
        var fecha = (DateTime)aud["FechaUtc"]!;
        Assert.InRange(fecha, antes, despues);
        var detalle = Parse((string)aud["Detalle"]!);
        Assert.Equal(["finProgramadoUtc", "inicioProgramadoUtc", "parametrosPersonalizados", "porcentajeMinimo", "titulo", "toleranciaMinutos"], Claves(detalle));
        Assert.Equal(J(inicio), detalle.GetProperty("inicioProgramadoUtc").GetString());
        Assert.Equal("[QA] Clase 1", detalle.GetProperty("titulo").GetString());
        SinDatosSensibles((string)aud["Detalle"]!);
    }

    [Fact]
    public async Task Crear_ConDesfase_SeGuardaEnUtc_YElDocenteDuenoPuedeCrear_ConParametrosPersonalizados()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();

        // 08:00 −06:00 = 14:00Z.
        var local = semana.AddHours(8).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        var localFin = semana.AddHours(11.5).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        var r = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, $$"""{"titulo":"[QA] Desfase","inicioProgramadoUtc":"{{local}}-06:00","finProgramadoUtc":"{{localFin}}-04:00"}""");
        Esperar(r, HttpStatusCode.Created);
        Assert.Equal(J(semana.AddHours(14)), r.Json.GetProperty("inicioProgramadoUtc").GetString());
        Assert.Equal(J(semana.AddHours(15.5)), r.Json.GetProperty("finProgramadoUtc").GetString()); // 11:30−04:00 = 15:30Z (otro desfase)
        Assert.Equal(semana.AddHours(14), (DateTime)(await FilaSesionAsync(r.Id))["InicioProgramadoUtc"]!);

        // Solo la tolerancia: personalizados = true y el porcentaje se copia del predeterminado.
        var p = await e.CrearSesionAsync(a, semana.AddDays(1).AddHours(14), token: e.Docente01, tolerancia: 0);
        Assert.Equal(0, p.Json.GetProperty("toleranciaMinutos").GetInt32());
        Assert.Equal(75m, p.Json.GetProperty("porcentajeMinimo").GetDecimal());
        Assert.True(p.Json.GetProperty("parametrosPersonalizados").GetBoolean());

        var q = await e.CrearSesionAsync(a, semana.AddDays(2).AddHours(14), token: e.Docente01, porcentaje: 100m);
        Assert.Equal(10, q.Json.GetProperty("toleranciaMinutos").GetInt32());
        Assert.Equal(100m, q.Json.GetProperty("porcentajeMinimo").GetDecimal());
        Assert.True(q.Json.GetProperty("parametrosPersonalizados").GetBoolean());

        Assert.Equal(e.UsuarioDocente01, Assert.Single(await AuditoriaAsync(p.Id))["UsuarioId"]);
    }

    [Fact]
    public async Task Crear_Validaciones400_404_422()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var inicio = SemanaAleatoria().AddHours(14);
        var ruta = $"/api/asignaturas/{a}/sesiones";
        var i = Iso(inicio);

        async Task Es400(object cuerpo, string? clave = null)
        {
            var r = await e.PedirAsync("POST", ruta, e.Admin, cuerpo);
            Esperar(r, HttpStatusCode.BadRequest);
            if (clave is not null)
            {
                Assert.Contains(r.Json.GetProperty("errors").EnumerateObject(), p => p.Name.EndsWith(clave, StringComparison.OrdinalIgnoreCase));
            }
        }

        await Es400($$"""{"titulo":"[QA] Sin zona","inicioProgramadoUtc":"{{inicio:yyyy-MM-ddTHH:mm:ss}}","finProgramadoUtc":"{{Iso(inicio.AddHours(1))}}"}""", "InicioProgramadoUtc");
        await Es400($$"""{"titulo":"[QA] Sin zona","inicioProgramadoUtc":"{{i}}","finProgramadoUtc":"{{inicio.AddHours(1):yyyy-MM-ddTHH:mm:ss}}"}""", "FinProgramadoUtc");
        await Es400(Sesion(inicio, 14), "FinProgramadoUtc"); // 14 min
        await Es400(Sesion(inicio, 481), "FinProgramadoUtc"); // 480:01 no es posible en minutos; 481
        await Es400($$"""{"titulo":"[QA] 14:59","inicioProgramadoUtc":"{{i}}","finProgramadoUtc":"{{Iso(inicio.AddMinutes(15).AddSeconds(-1))}}"}""", "FinProgramadoUtc");
        await Es400($$"""{"titulo":"[QA] 480:01","inicioProgramadoUtc":"{{i}}","finProgramadoUtc":"{{Iso(inicio.AddMinutes(480).AddSeconds(1))}}"}""", "FinProgramadoUtc");
        await Es400(Sesion(inicio, -60), "FinProgramadoUtc");
        await Es400(Sesion(inicio, 60, titulo: new string('x', 151)), "Titulo");
        await Es400(Sesion(inicio, 60, titulo: "   "), "Titulo");
        await Es400($$"""{"inicioProgramadoUtc":"{{i}}","finProgramadoUtc":"{{Iso(inicio.AddHours(1))}}"}""", "Titulo");
        await Es400($$"""{"titulo":"[QA] x","finProgramadoUtc":"{{Iso(inicio.AddHours(1))}}"}""", "InicioProgramadoUtc");
        await Es400(Sesion(inicio, 60, tolerancia: -1), "ToleranciaMinutos");
        await Es400(Sesion(inicio, 60, tolerancia: 61), "ToleranciaMinutos");
        await Es400(Sesion(inicio, 60, porcentaje: 100.01m), "PorcentajeMinimo");
        await Es400(Sesion(inicio, 60, porcentaje: 75.555m), "PorcentajeMinimo");
        await Es400("{", null);
        Esperar(await e.PedirAsync("POST", ruta, e.Admin, "{}", sinContentType: true), HttpStatusCode.UnsupportedMediaType);

        // Bordes que se aceptan: 15 y 480 minutos, tolerancia 0 y 60, porcentaje 0 y 100.
        await e.CrearSesionAsync(a, inicio, 15, tolerancia: 0, porcentaje: 0m);
        await e.CrearSesionAsync(a, inicio.AddDays(1), 480, tolerancia: 60, porcentaje: 100m);

        // 400 antes que 404; 404 de una asignatura inexistente.
        Esperar(await e.PedirAsync("POST", "/api/asignaturas/2147483647/sesiones", e.Admin, Sesion(inicio, 14)), HttpStatusCode.BadRequest);
        Esperar(await e.PedirAsync("POST", "/api/asignaturas/2147483647/sesiones", e.Admin, Sesion(inicio.AddDays(2))), HttpStatusCode.NotFound);

        // 422 INICIO_EN_PASADO (hora real del servidor), y en el borde exacto "ahora" con el reloj falso.
        Esperar(await e.PedirAsync("POST", ruta, e.Admin, Sesion(DateTime.UtcNow.AddMinutes(-1))), HttpStatusCode.UnprocessableEntity, "INICIO_EN_PASADO");
        Reloj.Fijar(inicio.AddDays(3));
        try
        {
            Esperar(await e.PedirAsync("POST", ruta, e.Admin, Sesion(inicio.AddDays(3))), HttpStatusCode.UnprocessableEntity, "INICIO_EN_PASADO");
            Esperar(await e.PedirAsync("POST", ruta, e.Admin, Sesion(inicio.AddDays(3).AddSeconds(1))), HttpStatusCode.Created);
        }
        finally
        {
            Reloj.Real();
        }

        Assert.Equal(3, await ContarSesionesAsync(a));
    }

    // =====================================================================================================
    // 1b. Listado: paginación y filtros
    // =====================================================================================================

    [Fact]
    public async Task Listar_PaginacionOrdenYFiltros()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var b = await e.AsignaturaAsync(e.DocenteId02);
        var semana = SemanaAleatoria();
        var ids = new List<int>();
        for (var d = 4; d >= 0; d--)
        {
            ids.Insert(0, (await e.CrearSesionAsync(a, semana.AddDays(d).AddHours(14))).Id); // creadas en orden inverso
        }

        var enB = (await e.CrearSesionAsync(b, semana.AddHours(14))).Id;
        var serie = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Admin, Recurrencia(F(semana.AddDays(7)), F(semana.AddDays(13)), ["Lunes", "Miercoles"]));
        Esperar(serie, HttpStatusCode.Created);
        var serieId = serie.Json.GetProperty("serieId").GetGuid();
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{ids[2]}/cancelar", e.Admin), HttpStatusCode.OK);

        async Task<JsonElement> Listar(string consulta, string? token = null)
        {
            var r = await e.PedirAsync("GET", "/api/sesiones?" + consulta, token ?? e.Admin);
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal(["items", "pagina", "tamano", "total"], Claves(r.Json));
            return r.Json;
        }

        int[] Ids(JsonElement p) => p.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()).ToArray();

        var todas = await Listar($"asignaturaId={a}&tamano=100");
        Assert.Equal(7, todas.GetProperty("total").GetInt32());
        var esperado = ids.Concat(serie.Json.GetProperty("sesiones").EnumerateArray().Select(s => s.GetProperty("id").GetInt32())).ToArray();
        Assert.Equal(esperado, Ids(todas)); // orden por InicioProgramadoUtc, Id (no por Id de creación)

        var p1 = await Listar($"asignaturaId={a}&tamano=2&pagina=1");
        var p4 = await Listar($"asignaturaId={a}&tamano=2&pagina=4");
        var p5 = await Listar($"asignaturaId={a}&tamano=2&pagina=5");
        Assert.Equal((7, 1, 2), (p1.GetProperty("total").GetInt32(), p1.GetProperty("pagina").GetInt32(), p1.GetProperty("tamano").GetInt32()));
        Assert.Equal(esperado[..2], Ids(p1));
        Assert.Equal(esperado[6..], Ids(p4));
        Assert.Empty(Ids(p5));
        Assert.Equal(7, p5.GetProperty("total").GetInt32());
        Assert.Equal(20, (await Listar($"asignaturaId={a}")).GetProperty("tamano").GetInt32()); // tamaño por defecto

        Assert.Equal([ids[2]], Ids(await Listar($"asignaturaId={a}&estado=Cancelada")));
        Assert.Equal(6, (await Listar($"asignaturaId={a}&estado=Programada")).GetProperty("total").GetInt32());
        Assert.Empty(Ids(await Listar($"asignaturaId={a}&estado=EnCurso")));

        // desde ≤ inicio < hasta (instantes con zona; también con desfase).
        var desde = Uri.EscapeDataString(Iso(semana.AddDays(1).AddHours(14)));
        var hasta = Uri.EscapeDataString(Iso(semana.AddDays(3).AddHours(14)));
        Assert.Equal([ids[1], ids[2]], Ids(await Listar($"asignaturaId={a}&desde={desde}&hasta={hasta}")));
        var desdeDesfase = Uri.EscapeDataString(semana.AddDays(1).AddHours(8).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "-06:00");
        Assert.Equal([ids[1], ids[2]], Ids(await Listar($"asignaturaId={a}&desde={desdeDesfase}&hasta={hasta}")));
        var vacia = await Listar($"asignaturaId={a}&desde={hasta}&hasta={desde}"); // desde > hasta: vacía, no 400
        Assert.Equal(0, vacia.GetProperty("total").GetInt32());

        Assert.Equal(serie.Json.GetProperty("sesiones").EnumerateArray().Select(s => s.GetProperty("id").GetInt32()), Ids(await Listar($"serieId={serieId}")));
        Assert.Empty(Ids(await Listar($"serieId={Guid.NewGuid()}")));
        var lejana = await Listar($"asignaturaId={a}&pagina=2147483647&tamano=100");
        Assert.Empty(Ids(lejana));
        Assert.Equal(7, lejana.GetProperty("total").GetInt32());

        // Alcance: docente02 no ve las de docente01; el Administrador ve las de ambos.
        Assert.Equal(0, (await Listar($"asignaturaId={a}", e.Docente02)).GetProperty("total").GetInt32());
        Assert.Equal([enB], Ids(await Listar($"asignaturaId={b}", e.Docente02)));
        Assert.Equal(7, (await Listar($"asignaturaId={a}", e.Docente01)).GetProperty("total").GetInt32());
        var desdeSemana = Uri.EscapeDataString(Iso(semana));
        var hastaSemana = Uri.EscapeDataString(Iso(semana.AddDays(14)));
        Assert.Equal(8, (await Listar($"desde={desdeSemana}&hasta={hastaSemana}&tamano=100")).GetProperty("total").GetInt32());

        // 400 de los parámetros.
        foreach (var malo in new[]
        {
            "desde=" + semana.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture), // sin zona
            "hasta=" + semana.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), // sin zona
            "estado=programada", "estado=Borrada", "tamano=0", "tamano=101", "pagina=0", "asignaturaId=0", "serieId=abc", "desde=no-es-fecha",
        })
        {
            Esperar(await e.PedirAsync("GET", "/api/sesiones?" + malo, e.Admin), HttpStatusCode.BadRequest);
        }
    }

    // =====================================================================================================
    // 2. Edición y cancelación
    // =====================================================================================================

    [Fact]
    public async Task Editar_SinCambiosNoAudita_CambiosAuditaSoloLoCambiado_NullVuelveAPredeterminados()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var inicio = semana.AddHours(14);
        var s = await e.CrearSesionAsync(a, inicio, 60, titulo: "[QA] Original");
        var ruta = $"/api/sesiones/{s.Id}";
        var huella0 = await HuellaAsync();

        // Sin cambios efectivos (con espacios y porcentaje 75.00 ≡ null → predeterminado 75): 200 sin auditoría.
        var igual = await e.PedirAsync("PUT", ruta, e.Docente01, new { titulo = "  [QA] Original ", inicioProgramadoUtc = inicio, finProgramadoUtc = inicio.AddMinutes(60) });
        Esperar(igual, HttpStatusCode.OK);
        Assert.Equal(s.Texto, igual.Texto);
        Assert.Equal(1, await ContarAuditoriaAsync(s.Id));
        Assert.Equal(huella0, await HuellaAsync());

        // Cambios: título y horario.
        var nuevoInicio = inicio.AddHours(1);
        var r = await e.PedirAsync("PUT", ruta, e.Docente01, Sesion(nuevoInicio, 90, "[QA] Editada"));
        Esperar(r, HttpStatusCode.OK);
        Assert.Equal("[QA] Editada", r.Json.GetProperty("titulo").GetString());
        Assert.Equal(J(nuevoInicio), r.Json.GetProperty("inicioProgramadoUtc").GetString());
        Assert.Equal(s.Json.GetProperty("asignatura").GetRawText(), r.Json.GetProperty("asignatura").GetRawText()); // la asignatura no cambia
        var mod = (await AuditoriaAsync(s.Id))[^1];
        Assert.Equal(("Modificada", e.UsuarioDocente01), ((string)mod["Accion"]!, (int)mod["UsuarioId"]!));
        var d = Parse((string)mod["Detalle"]!);
        Assert.Equal(["finProgramadoUtc", "inicioProgramadoUtc", "titulo"], Claves(d));
        Assert.Equal("[QA] Original", d.GetProperty("titulo").GetProperty("antes").GetString());
        Assert.Equal("[QA] Editada", d.GetProperty("titulo").GetProperty("despues").GetString());
        Assert.Equal(J(inicio), d.GetProperty("inicioProgramadoUtc").GetProperty("antes").GetString());
        Assert.Equal(J(nuevoInicio), d.GetProperty("inicioProgramadoUtc").GetProperty("despues").GetString());
        Assert.Equal(J(nuevoInicio.AddMinutes(90)), d.GetProperty("finProgramadoUtc").GetProperty("despues").GetString());

        // Parámetros propios.
        var p = await e.PedirAsync("PUT", ruta, e.Admin, Sesion(nuevoInicio, 90, "[QA] Editada", tolerancia: 20));
        Esperar(p, HttpStatusCode.OK);
        Assert.True(p.Json.GetProperty("parametrosPersonalizados").GetBoolean());
        Assert.Equal(20, p.Json.GetProperty("toleranciaMinutos").GetInt32());
        Assert.Equal(["parametrosPersonalizados", "toleranciaMinutos"], Claves(Parse((string)(await AuditoriaAsync(s.Id))[^1]["Detalle"]!)));

        // Cambian los predeterminados de la asignatura: la sesión NO cambia...
        Esperar(await e.PedirAsync("PUT", $"/api/asignaturas/{a}/parametros-asistencia", e.Admin, new { toleranciaMinutosPredeterminada = 15, porcentajeMinimoPredeterminado = 80.5m }), HttpStatusCode.OK);
        var sinTocar = await e.PedirAsync("GET", ruta, e.Admin);
        Assert.Equal(20, sinTocar.Json.GetProperty("toleranciaMinutos").GetInt32());
        Assert.Equal(75m, sinTocar.Json.GetProperty("porcentajeMinimo").GetDecimal());

        // ...hasta que se edita con null en ambos: vuelve a copiar los predeterminados VIGENTES.
        var n = await e.PedirAsync("PUT", ruta, e.Admin, new { titulo = "[QA] Editada", inicioProgramadoUtc = nuevoInicio, finProgramadoUtc = nuevoInicio.AddMinutes(90), toleranciaMinutos = (int?)null, porcentajeMinimo = (decimal?)null });
        Esperar(n, HttpStatusCode.OK);
        Assert.Equal((15, 80.5m, false), (n.Json.GetProperty("toleranciaMinutos").GetInt32(), n.Json.GetProperty("porcentajeMinimo").GetDecimal(), n.Json.GetProperty("parametrosPersonalizados").GetBoolean()));
        var dn = Parse((string)(await AuditoriaAsync(s.Id))[^1]["Detalle"]!);
        Assert.Equal(["parametrosPersonalizados", "porcentajeMinimo", "toleranciaMinutos"], Claves(dn));
        Assert.Equal(20, dn.GetProperty("toleranciaMinutos").GetProperty("antes").GetInt32());
        Assert.Equal(15, dn.GetProperty("toleranciaMinutos").GetProperty("despues").GetInt32());
        Assert.Equal(4, await ContarAuditoriaAsync(s.Id)); // Creada + 3 Modificada

        // Validación (400 antes que 404), 404, 422 y asignatura inactiva (permitido).
        Esperar(await e.PedirAsync("PUT", ruta, e.Admin, Sesion(nuevoInicio, 14)), HttpStatusCode.BadRequest);
        Esperar(await e.PedirAsync("PUT", "/api/sesiones/2147483647", e.Admin, Sesion(nuevoInicio, 14)), HttpStatusCode.BadRequest);
        Esperar(await e.PedirAsync("PUT", "/api/sesiones/2147483647", e.Admin, Sesion(nuevoInicio)), HttpStatusCode.NotFound);
        Esperar(await e.PedirAsync("PUT", ruta, e.Admin, Sesion(DateTime.UtcNow.AddMinutes(-5))), HttpStatusCode.UnprocessableEntity, "INICIO_EN_PASADO");
        await e.CambiarEstadoAsignaturaAsync(a, false);
        // Un asignaturaId en el cuerpo se ignora: la asignatura no cambia.
        var otraAsignatura = await e.AsignaturaAsync(e.DocenteId01);
        var conAsignatura = await e.PedirAsync("PUT", ruta, e.Admin, $$"""{"asignaturaId":{{otraAsignatura}},"titulo":"[QA] Editada","inicioProgramadoUtc":"{{Iso(nuevoInicio)}}","finProgramadoUtc":"{{Iso(nuevoInicio.AddMinutes(90))}}"}""");
        Esperar(conAsignatura, HttpStatusCode.OK);
        Assert.Equal(a, conAsignatura.Json.GetProperty("asignatura").GetProperty("id").GetInt32());
        Assert.Equal(a, (int)(await FilaSesionAsync(s.Id))["AsignaturaId"]!);
        var inactiva = await e.PedirAsync("PUT", ruta, e.Admin, Sesion(nuevoInicio, 90, "[QA] Con la asignatura inactiva"));
        Esperar(inactiva, HttpStatusCode.OK);
        Assert.Equal(5, await ContarAuditoriaAsync(s.Id));
    }

    [Fact]
    public async Task Cancelar_ConYSinCuerpo_SinContentType_415_Motivo_YLiberaElHorario()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var s = new List<int>();
        for (var i = 0; i < 7; i++)
        {
            s.Add((await e.CrearSesionAsync(a, semana.AddDays(i).AddHours(14))).Id);
        }

        async Task<JsonElement> Motivo(int id)
        {
            var aud = (await AuditoriaAsync(id))[^1];
            Assert.Equal("Cancelada", aud["Accion"]);
            Assert.Equal(e.UsuarioDocente01, aud["UsuarioId"]);
            return Parse((string)aud["Detalle"]!).GetProperty("motivo");
        }

        // Con cuerpo JSON.
        var r0 = await e.PedirAsync("POST", $"/api/sesiones/{s[0]}/cancelar", e.Docente01, new { motivo = "  Feriado nacional  " });
        Esperar(r0, HttpStatusCode.OK);
        Assert.Equal("Cancelada", r0.Json.GetProperty("estado").GetString());
        Assert.Equal("Feriado nacional", (await Motivo(s[0])).GetString());

        // Sin cuerpo y sin Content-Type.
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[1]}/cancelar", e.Docente01), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, (await Motivo(s[1])).ValueKind);

        // Cuerpo vacío con Content-Type JSON, y "{}".
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[2]}/cancelar", e.Docente01, string.Empty), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[3]}/cancelar", e.Docente01, "{}"), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[3]}/cancelar", e.Docente01, "{}"), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Cancelada");

        // Motivo en blanco → null; 500 caracteres → se guarda completo; 501 → 400 sin cambios.
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[4]}/cancelar", e.Docente01, new { motivo = "   " }), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, (await Motivo(s[4])).ValueKind);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[5]}/cancelar", e.Docente01, new { motivo = new string('m', 501) }), HttpStatusCode.BadRequest);
        Assert.Equal("Programada", (await FilaSesionAsync(s[5]))["Estado"]);
        var largo = "Ñandú \"<&>\" " + new string('m', 488);
        Assert.Equal(500, largo.Length);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[5]}/cancelar", e.Docente01, new { motivo = largo }), HttpStatusCode.OK);
        Assert.Equal(largo, (await Motivo(s[5])).GetString());

        // Cuerpo NO vacío sin Content-Type → 415 (sin cambios); cuerpo inválido → 400.
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[6]}/cancelar", e.Docente01, "{\"motivo\":\"x\"}", sinContentType: true), HttpStatusCode.UnsupportedMediaType);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[6]}/cancelar", e.Docente01, "{\"motivo\":"), HttpStatusCode.BadRequest);
        Assert.Equal("Programada", (await FilaSesionAsync(s[6]))["Estado"]);
        Assert.Equal(1, await ContarAuditoriaAsync(s[6]));

        // Se permite con la asignatura inactiva.
        await e.CambiarEstadoAsignaturaAsync(a, false);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s[6]}/cancelar", e.Admin), HttpStatusCode.OK);
        await e.CambiarEstadoAsignaturaAsync(a, true);

        // Una sesión cancelada libera su horario (índice filtrado y conflictos ignoran las canceladas).
        var otra = await e.CrearSesionAsync(a, semana.AddHours(14));
        Assert.NotEqual(s[0], otra.Id);
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.SesionesClase WHERE AsignaturaId = @a AND InicioProgramadoUtc = @i AND Estado <> N'Cancelada'", ("@a", a), ("@i", semana.AddHours(14))));

        // 404 de una sesión inexistente.
        Esperar(await e.PedirAsync("POST", "/api/sesiones/2147483647/cancelar", e.Admin), HttpStatusCode.NotFound);
    }

    // =====================================================================================================
    // 3. Inicio y finalización (fechas del servidor, ventana, en curso, inactiva)
    // =====================================================================================================

    [Fact]
    public async Task Iniciar_VentanaEnSusBordes_FechasRealesDelServidor_YFinalizar()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var t1 = semana.AddHours(14);
        var t2 = semana.AddDays(1).AddHours(14);
        var s1 = (await e.CrearSesionAsync(a, t1, 90)).Id;
        var s2 = (await e.CrearSesionAsync(a, t2, 90)).Id;
        try
        {
            // 1 tick antes de la ventana y 1 tick después del fin programado → 422, sin cambios.
            foreach (var fuera in new[] { t1.AddMinutes(-60).AddTicks(-1), t1.AddMinutes(90).AddTicks(1), t1.AddDays(-1) })
            {
                Reloj.Fijar(fuera);
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s1}/iniciar", e.Docente01), HttpStatusCode.UnprocessableEntity, "FUERA_DE_VENTANA");
            }

            Assert.Equal("Programada", (await FilaSesionAsync(s1))["Estado"]);
            Assert.Equal(1, await ContarAuditoriaAsync(s1));

            // Borde inferior exacto (inicio − 60 min) → 200. El cliente intenta mandar su propia hora: se ignora.
            var ahora = t1.AddMinutes(-60);
            Reloj.Fijar(ahora);
            var r = await e.PedirAsync("POST", $"/api/sesiones/{s1}/iniciar", e.Docente01, new { inicioRealUtc = "2000-01-01T00:00:00Z" });
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal("EnCurso", r.Json.GetProperty("estado").GetString());
            Assert.Equal(J(ahora), r.Json.GetProperty("inicioRealUtc").GetString());
            Assert.Equal(JsonValueKind.Null, r.Json.GetProperty("finRealUtc").ValueKind);
            var ini = (await AuditoriaAsync(s1))[^1];
            Assert.Equal(("Iniciada", e.UsuarioDocente01, ahora), ((string)ini["Accion"]!, (int)ini["UsuarioId"]!, (DateTime)ini["FechaUtc"]!));
            Assert.Equal("{\"inicioRealUtc\":\"" + J(ahora) + "\"}", ini["Detalle"]);

            // Iniciar dos veces → 409 con estadoActual.
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s1}/iniciar", e.Docente01), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "EnCurso");

            // Finalizar ANTES de la hora programada está permitido; FinRealUtc la fija el servidor.
            var fin = t1.AddMinutes(-30);
            Reloj.Fijar(fin);
            var f = await e.PedirAsync("POST", $"/api/sesiones/{s1}/finalizar", e.Docente01, new { finRealUtc = "2000-01-01T00:00:00Z" });
            Esperar(f, HttpStatusCode.OK);
            Assert.Equal(("Finalizada", J(ahora), J(fin)), (f.Json.GetProperty("estado").GetString(), f.Json.GetProperty("inicioRealUtc").GetString(), f.Json.GetProperty("finRealUtc").GetString()));
            Assert.Equal("{\"finRealUtc\":\"" + J(fin) + "\"}", (await AuditoriaAsync(s1))[^1]["Detalle"]);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s1}/finalizar", e.Docente01), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Finalizada");

            // Borde superior exacto (== fin programado) → 200; el reloj retrocede antes de finalizar:
            // FinRealUtc = max(ahora, InicioRealUtc).
            var finProgramado = t2.AddMinutes(90);
            Reloj.Fijar(finProgramado);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s2}/iniciar", e.Admin), HttpStatusCode.OK);
            Reloj.Fijar(finProgramado.AddMinutes(-10));
            var f2 = await e.PedirAsync("POST", $"/api/sesiones/{s2}/finalizar", e.Admin);
            Esperar(f2, HttpStatusCode.OK);
            Assert.Equal(J(finProgramado), f2.Json.GetProperty("finRealUtc").GetString());
            var fila = await FilaSesionAsync(s2);
            Assert.True((DateTime)fila["FinRealUtc"]! >= (DateTime)fila["InicioRealUtc"]!);
            Assert.Equal(["Creada", "Iniciada", "Finalizada"], (await AuditoriaAsync(s2)).Select(x => (string)x["Accion"]!));
            Assert.All(await AuditoriaAsync(s2), x => Assert.Equal(e.AdminId, x["UsuarioId"]));

            // Ventana con la hora REAL: una sesión de 2030+ no se puede iniciar hoy.
            Reloj.Real();
            var s3 = (await e.CrearSesionAsync(a, t2.AddDays(1))).Id;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s3}/iniciar", e.Docente01), HttpStatusCode.UnprocessableEntity, "FUERA_DE_VENTANA");
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Iniciar_DocenteConSesionEnCurso_EntreAsignaturas_YOtroDocenteNoBloquea_YAsignaturaInactiva()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var b = await e.AsignaturaAsync(e.DocenteId01);
        var c = await e.AsignaturaAsync(e.DocenteId02);
        var semana = SemanaAleatoria();
        var t = semana.AddHours(14);
        var sa = (await e.CrearSesionAsync(a, t, 60)).Id;
        var sb = (await e.CrearSesionAsync(b, t.AddHours(2), 60)).Id;
        var sc = (await e.CrearSesionAsync(c, t.AddHours(2), 60)).Id;
        try
        {
            Reloj.Fijar(t);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sa}/iniciar", e.Docente01), HttpStatusCode.OK);

            Reloj.Fijar(t.AddHours(2));
            var r = await e.PedirAsync("POST", $"/api/sesiones/{sb}/iniciar", e.Docente01);
            Esperar(r, HttpStatusCode.Conflict, "DOCENTE_CON_SESION_EN_CURSO");
            Assert.Contains(sa.ToString(CultureInfo.InvariantCulture), r.Detalle!, StringComparison.Ordinal);
            Assert.Equal("Programada", (await FilaSesionAsync(sb))["Estado"]);

            // Otro docente sí puede iniciar a la misma hora.
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sc}/iniciar", e.Docente02), HttpStatusCode.OK);

            // Al finalizar la primera, ya se puede.
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sa}/finalizar", e.Docente01), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sb}/iniciar", e.Docente01), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sb}/finalizar", e.Docente01), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sc}/finalizar", e.Docente02), HttpStatusCode.OK);

            // ASIGNATURA_INACTIVA: iniciar (dentro de la ventana), crear y recurrencia → 422; cancelar y editar → 200.
            Reloj.Real();
            var sd = (await e.CrearSesionAsync(a, t.AddDays(1))).Id;
            var se = (await e.CrearSesionAsync(a, t.AddDays(2))).Id;
            await e.CambiarEstadoAsignaturaAsync(a, false);
            Reloj.Fijar(t.AddDays(1));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sd}/iniciar", e.Docente01), HttpStatusCode.UnprocessableEntity, "ASIGNATURA_INACTIVA");
            Reloj.Real();
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t.AddDays(3))), HttpStatusCode.UnprocessableEntity, "ASIGNATURA_INACTIVA");
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, Recurrencia(F(t.AddDays(7)), F(t.AddDays(14)), ["Lunes"])), HttpStatusCode.UnprocessableEntity, "ASIGNATURA_INACTIVA");
            Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{se}", e.Docente01, Sesion(t.AddDays(2), 60, "[QA] Editada inactiva")), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sd}/cancelar", e.Docente01), HttpStatusCode.OK);
            Assert.Equal(1, await ContarAuditoriaAsync(sd, "Cancelada"));
            Assert.Equal(0, await ContarAuditoriaAsync(sd, "Iniciada"));
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 4. Matriz estado × acción y orden 409 → 422
    // =====================================================================================================

    public static TheoryData<string, string, int, string?> Matriz()
    {
        var datos = new TheoryData<string, string, int, string?>();
        var estados = new[] { "Programada", "EnCurso", "Finalizada", "Procesada", "Cancelada" };
        foreach (var estado in estados)
        {
            datos.Add(estado, "iniciar", estado == "Programada" ? 200 : 409, estado == "Programada" ? null : "TRANSICION_NO_PERMITIDA");
            datos.Add(estado, "finalizar", estado == "EnCurso" ? 200 : 409, estado == "EnCurso" ? null : "TRANSICION_NO_PERMITIDA");
            datos.Add(estado, "cancelar", estado == "Programada" ? 200 : 409, estado == "Programada" ? null : "TRANSICION_NO_PERMITIDA");
            datos.Add(estado, "editar", estado == "Programada" ? 200 : 409, estado == "Programada" ? null : "SESION_NO_EDITABLE");
        }

        return datos;
    }

    [Fact]
    public async Task MatrizDeTransiciones_EstadoPorAccion_409ConEstadoActualYSinCambios()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var casos = Matriz().Select(f => ((string)f[0], (string)f[1], (int)f[2], (string?)f[3])).ToList();
        Assert.Equal(20, casos.Count);
        try
        {
            var i = 0;
            foreach (var (estado, accion, codigo, codigoError) in casos)
            {
                var inicio = semana.AddHours(3 * i++);
                Reloj.Real();
                var id = (await e.CrearSesionAsync(a, inicio, 60)).Id;
                var estadoSesion = Enum.Parse<EstadoSesion>(estado);
                if (estadoSesion != EstadoSesion.Programada)
                {
                    await ForzarEstadoAsync(
                        e.Base,
                        id,
                        estadoSesion,
                        estadoSesion is EstadoSesion.EnCurso or EstadoSesion.Finalizada or EstadoSesion.Procesada ? inicio : null,
                        estadoSesion is EstadoSesion.Finalizada or EstadoSesion.Procesada ? inicio.AddMinutes(50) : null);
                }

                var filaAntes = string.Join("|", (await FilaSesionAsync(id)).Values);
                var auditoriaAntes = await ContarAuditoriaAsync(id);
                Reloj.Fijar(inicio); // dentro de la ventana: solo decide el estado
                var r = accion == "editar"
                    ? await e.PedirAsync("PUT", $"/api/sesiones/{id}", e.Docente01, Sesion(inicio.AddMinutes(30), 60, "[QA] Matriz"))
                    : await e.PedirAsync("POST", $"/api/sesiones/{id}/{accion}", e.Docente01);

                Assert.True((int)r.Codigo == codigo, $"{estado} × {accion}: esperado {codigo}, obtenido {r}");
                if (codigo == 409)
                {
                    Esperar(r, HttpStatusCode.Conflict, codigoError, estado);
                    Assert.Equal(filaAntes, string.Join("|", (await FilaSesionAsync(id)).Values));
                    Assert.Equal(auditoriaAntes, await ContarAuditoriaAsync(id));
                }
                else
                {
                    Assert.Equal(auditoriaAntes + 1, await ContarAuditoriaAsync(id));
                }

                // Se neutraliza (cancelada por SQL) para que una sesión EnCurso no afecte al caso siguiente.
                await ForzarEstadoAsync(e.Base, id, EstadoSesion.Cancelada);
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task OrdenDeComprobacion_409PorEstadoAntesQue422_Y400Antes404()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var t = semana.AddHours(14);
        var cancelada = (await e.CrearSesionAsync(a, t)).Id;
        var enCurso = (await e.CrearSesionAsync(a, t.AddHours(2))).Id;
        var finalizada = (await e.CrearSesionAsync(a, t.AddHours(4))).Id;
        var programada = (await e.CrearSesionAsync(a, t.AddHours(6))).Id;
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{cancelada}/cancelar", e.Admin), HttpStatusCode.OK);
        await ForzarEstadoAsync(e.Base, enCurso, EstadoSesion.EnCurso, t.AddHours(2));
        await ForzarEstadoAsync(e.Base, finalizada, EstadoSesion.Finalizada, t.AddHours(4), t.AddHours(5));
        await e.CambiarEstadoAsignaturaAsync(a, false);
        try
        {
            // Fuera de la ventana Y con la asignatura inactiva: aun así 409 por estado.
            Reloj.Fijar(t.AddDays(-10));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{cancelada}/iniciar", e.Docente01), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Cancelada");
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{finalizada}/iniciar", e.Docente01), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Finalizada");
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{enCurso}/iniciar", e.Docente01), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "EnCurso");

            // Editar una sesión no programada con un inicio en el pasado: 409 SESION_NO_EDITABLE, no 422.
            Reloj.Real();
            Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{enCurso}", e.Docente01, Sesion(DateTime.UtcNow.AddDays(-1))), HttpStatusCode.Conflict, "SESION_NO_EDITABLE", "EnCurso");
            Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{cancelada}", e.Docente01, Sesion(DateTime.UtcNow.AddDays(-1))), HttpStatusCode.Conflict, "SESION_NO_EDITABLE", "Cancelada");

            // Pero la validación (400) va antes: un cuerpo inválido sobre una sesión cancelada → 400.
            Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{cancelada}", e.Docente01, Sesion(t, 14)), HttpStatusCode.BadRequest);

            // Una programada fuera de la ventana con la asignatura inactiva: 422 (la inactiva se informa primero).
            Reloj.Fijar(t.AddDays(-10));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{programada}/iniciar", e.Docente01), HttpStatusCode.UnprocessableEntity, "ASIGNATURA_INACTIVA");
            await e.CambiarEstadoAsignaturaAsync(a, true);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{programada}/iniciar", e.Docente01), HttpStatusCode.UnprocessableEntity, "FUERA_DE_VENTANA");

            // 404 antes que todo lo demás para una sesión inexistente.
            Esperar(await e.PedirAsync("POST", "/api/sesiones/2147483647/iniciar", e.Docente01), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", "/api/sesiones/2147483647/finalizar", e.Docente01), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("GET", "/api/sesiones/2147483647/auditoria", e.Admin), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("GET", "/api/sesiones/0", e.Admin), HttpStatusCode.NotFound);
        }
        finally
        {
            Reloj.Real();
        }
    }

    /// <summary>Precisión "Edición de una sesión vencida": no se puede editar ni el título (422); solo cancelar.</summary>
    [Fact]
    public async Task SesionVencida_NoSeEditaNiElTitulo_SoloSeCancela()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);
        var s = (await e.CrearSesionAsync(a, t, 60, e.Docente01, titulo: "[QA] Vencida")).Id;
        try
        {
            Reloj.Fijar(t.AddHours(2)); // pasó el inicio (y el fin) sin iniciarse
            var fila = string.Join("|", (await FilaSesionAsync(s)).Values);
            Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(t, 60, "[QA] Solo el título")), HttpStatusCode.UnprocessableEntity, "INICIO_EN_PASADO");
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.UnprocessableEntity, "FUERA_DE_VENTANA");
            Assert.Equal(fila, string.Join("|", (await FilaSesionAsync(s)).Values));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/cancelar", e.Docente01, new { motivo = "Vencida" }), HttpStatusCode.OK);
            Assert.Equal(["Creada", "Cancelada"], (await AuditoriaAsync(s)).Select(x => (string)x["Accion"]!));
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 5 y 6. Permisos por rol y acceso a lo ajeno (positivos y 404; los 401/403 completos, en SesionesPermisosTests)
    // =====================================================================================================

    [Fact]
    public async Task Permisos_RolesAjenoYMatricula()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var s = (await e.CrearSesionAsync(a, semana.AddHours(14), token: e.Docente01)).Id;
        var (_, _, activo) = await e.EstudianteAsync(a);
        var (_, _, retirado) = await e.EstudianteAsync(a, retirar: true);
        var (_, _, libre) = await e.EstudianteAsync();
        var (_, docenteSinFicha) = await e.UsuarioAsync(RolUsuario.Docente);

        var escrituras = new (string Metodo, string Ruta, object? Cuerpo)[]
        {
            ("PUT", $"/api/sesiones/{s}", Sesion(semana.AddHours(15))),
            ("POST", $"/api/sesiones/{s}/iniciar", null),
            ("POST", $"/api/sesiones/{s}/finalizar", null),
            ("POST", $"/api/sesiones/{s}/cancelar", null),
            ("POST", $"/api/asignaturas/{a}/sesiones", Sesion(semana.AddDays(1).AddHours(14))),
            ("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", Recurrencia(F(semana.AddDays(14)), F(semana.AddDays(20)), ["Lunes"])),
            ("GET", $"/api/sesiones/{s}/auditoria", null),
            ("GET", $"/api/asignaturas/{a}/parametros-asistencia", null),
        };

        // Docente AJENO (docente02) y Docente sin ficha: 404 en todo lo de la asignatura o sesión ajena.
        foreach (var token in new[] { e.Docente02, docenteSinFicha })
        {
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}", token), HttpStatusCode.NotFound);
            foreach (var (metodo, ruta, cuerpo) in escrituras)
            {
                Esperar(await e.PedirAsync(metodo, ruta, token, cuerpo), HttpStatusCode.NotFound);
            }

            var lista = await e.PedirAsync("GET", $"/api/sesiones?asignaturaId={a}", token);
            Esperar(lista, HttpStatusCode.OK);
            Assert.Equal(0, lista.Json.GetProperty("total").GetInt32());
        }

        // Las sesiones demo tampoco son visibles para quien no tiene acceso (solo lectura).
        Esperar(await e.PedirAsync("GET", "/api/sesiones/2", e.Docente02), HttpStatusCode.NotFound);
        Esperar(await e.PedirAsync("GET", "/api/sesiones/2", activo), HttpStatusCode.NotFound);

        // Estudiante sin ficha: listado vacío y 404. El Administrador y el docente dueño leen las sesiones demo (solo lectura).
        var (_, estudianteSinFicha) = await e.UsuarioAsync(RolUsuario.Estudiante);
        Assert.Equal(0, (await e.PedirAsync("GET", "/api/sesiones", estudianteSinFicha)).Json.GetProperty("total").GetInt32());
        Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}", estudianteSinFicha), HttpStatusCode.NotFound);
        var demo1 = await e.PedirAsync("GET", "/api/sesiones/1", e.Admin);
        Esperar(demo1, HttpStatusCode.OK);
        Assert.Equal(("Finalizada", 10, 75m, false), (demo1.Json.GetProperty("estado").GetString(), demo1.Json.GetProperty("toleranciaMinutos").GetInt32(), demo1.Json.GetProperty("porcentajeMinimo").GetDecimal(), demo1.Json.GetProperty("parametrosPersonalizados").GetBoolean()));
        Esperar(await e.PedirAsync("GET", "/api/sesiones/2", e.Docente01), HttpStatusCode.OK);
        var auditoriaDemo = await e.PedirAsync("GET", "/api/sesiones/2/auditoria", e.Docente01);
        Esperar(auditoriaDemo, HttpStatusCode.OK);
        Assert.Equal(0, auditoriaDemo.Json.GetArrayLength());

        // No existe DELETE de sesiones (se cancelan).
        Esperar(await e.PedirAsync("DELETE", $"/api/sesiones/{s}", e.Admin), HttpStatusCode.MethodNotAllowed);

        // Nada cambió con los intentos ajenos.
        Assert.Equal(1, await ContarSesionesAsync(a));
        Assert.Equal(1, await ContarAuditoriaAsync(s));
        Assert.Equal("Programada", (await FilaSesionAsync(s))["Estado"]);

        // Estudiante con matrícula activa: lee; en cualquier escritura, auditoría o parámetros → 403.
        var leida = await e.PedirAsync("GET", $"/api/sesiones/{s}", activo);
        Esperar(leida, HttpStatusCode.OK);
        var lst = await e.PedirAsync("GET", "/api/sesiones", activo);
        Assert.Equal([s], lst.Json.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));
        foreach (var (metodo, ruta, cuerpo) in escrituras)
        {
            Esperar(await e.PedirAsync(metodo, ruta, activo, cuerpo), HttpStatusCode.Forbidden);
        }

        Esperar(await e.PedirAsync("PUT", $"/api/asignaturas/{a}/parametros-asistencia", activo, new { toleranciaMinutosPredeterminada = 1, porcentajeMinimoPredeterminado = 1 }), HttpStatusCode.Forbidden);
        Esperar(await e.PedirAsync("GET", "/api/auditoria/sesiones", activo), HttpStatusCode.Forbidden);

        // Estudiante con la matrícula retirada o sin matrícula: 404 y listado vacío.
        foreach (var token in new[] { retirado, libre })
        {
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}", token), HttpStatusCode.NotFound);
            var l = await e.PedirAsync("GET", $"/api/sesiones?asignaturaId={a}", token);
            Assert.Equal(0, l.Json.GetProperty("total").GetInt32());
        }

        // Docente dueño: todo menos PUT de parámetros y la auditoría global (403).
        Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}", e.Docente01), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}/auditoria", e.Docente01), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("GET", $"/api/asignaturas/{a}/parametros-asistencia", e.Docente01), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("PUT", $"/api/asignaturas/{a}/parametros-asistencia", e.Docente01, new { toleranciaMinutosPredeterminada = 1, porcentajeMinimoPredeterminado = 1 }), HttpStatusCode.Forbidden);
        Esperar(await e.PedirAsync("GET", "/api/auditoria/sesiones", e.Docente01), HttpStatusCode.Forbidden);
        Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(semana.AddHours(15), 60, "[QA] Del dueño")), HttpStatusCode.OK);

        // Administrador: todo.
        Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}/auditoria", e.Admin), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("PUT", $"/api/asignaturas/{a}/parametros-asistencia", e.Admin, new { toleranciaMinutosPredeterminada = 12, porcentajeMinimoPredeterminado = 70 }), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("GET", $"/api/auditoria/sesiones?sesionId={s}", e.Admin), HttpStatusCode.OK);

        // Retirar la matrícula del estudiante activo le quita el acceso de inmediato.
        var fichaActivo = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT m.EstudianteId FROM academico.Matriculas m WHERE m.AsignaturaId = @a AND m.Estado = N'Activa'", ("@a", a)))["EstudianteId"];
        Esperar(await e.PedirAsync("PATCH", $"/api/asignaturas/{a}/matriculas/{fichaActivo}", e.Admin, new { estado = "Retirada" }), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}", activo), HttpStatusCode.NotFound);

        // Anónimo: 401.
        Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}", null), HttpStatusCode.Unauthorized);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", null), HttpStatusCode.Unauthorized);
    }

    // =====================================================================================================
    // 7. Recurrencia
    // =====================================================================================================

    [Fact]
    public async Task Recurrencia_LunesYMiercoles1900_Tegucigalpa_Serie_Repetida409_TodoONada_EIndependencia()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var lunes = SemanaAleatoria();
        var cuerpo = Recurrencia(F(lunes), F(lunes.AddDays(13)), ["Lunes", "Miercoles"], "19:00", 100, titulo: "[QA] Programación Móvil I");
        var antes = DateTime.UtcNow.AddSeconds(-1);
        var r = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, cuerpo);
        Esperar(r, HttpStatusCode.Created);

        Assert.Equal(["serieId", "sesiones", "total"], Claves(r.Json));
        var serieId = r.Json.GetProperty("serieId").GetGuid();
        Assert.NotEqual(Guid.Empty, serieId);
        Assert.Equal($"/api/sesiones?serieId={serieId:D}", r.Location!.OriginalString);
        Assert.Equal(4, r.Json.GetProperty("total").GetInt32());
        var sesiones = r.Json.GetProperty("sesiones").EnumerateArray().ToList();
        Assert.Equal(
            [J(lunes.AddDays(1).AddHours(1)), J(lunes.AddDays(3).AddHours(1)), J(lunes.AddDays(8).AddHours(1)), J(lunes.AddDays(10).AddHours(1))],
            sesiones.Select(s => s.GetProperty("inicioProgramadoUtc").GetString()));
        Assert.All(sesiones, s =>
        {
            Assert.Equal(J(DateTime.Parse(s.GetProperty("inicioProgramadoUtc").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal).AddMinutes(100)), s.GetProperty("finProgramadoUtc").GetString());
            Assert.Equal(serieId, s.GetProperty("serieId").GetGuid());
            Assert.Equal("Programada", s.GetProperty("estado").GetString());
            Assert.Equal("[QA] Programación Móvil I", s.GetProperty("titulo").GetString());
            Assert.Equal((10, 75m, false), (s.GetProperty("toleranciaMinutos").GetInt32(), s.GetProperty("porcentajeMinimo").GetDecimal(), s.GetProperty("parametrosPersonalizados").GetBoolean()));
        });
        var ids = sesiones.Select(s => s.GetProperty("id").GetInt32()).ToList();
        Assert.Equal(4, ids.Distinct().Count());

        // La Location sirve para consultar la serie.
        var porSerie = await e.PedirAsync("GET", r.Location.OriginalString, e.Docente01);
        Esperar(porSerie, HttpStatusCode.OK);
        Assert.Equal(ids, porSerie.Json.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetInt32()));

        // Una entrada Creada por sesión, con la serie en el detalle.
        foreach (var id in ids)
        {
            var aud = Assert.Single(await AuditoriaAsync(id));
            Assert.Equal(("Creada", e.UsuarioDocente01), ((string)aud["Accion"]!, (int)aud["UsuarioId"]!));
            Assert.True((DateTime)aud["FechaUtc"]! >= antes);
            Assert.Equal(serieId, Parse((string)aud["Detalle"]!).GetProperty("serieId").GetGuid());
        }

        // Repetida: choca consigo misma → 409 con la lista, sin duplicados.
        var rep = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, cuerpo);
        Esperar(rep, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.All(ids, id => Assert.Contains($"sesión {id} ", rep.Detalle!, StringComparison.Ordinal));
        Assert.Equal(4, await ContarSesionesAsync(a));

        // Todo o nada: una serie de 4 sesiones donde SOLO la última choca → 409 y no se crea ninguna.
        var chocante = (await e.CrearSesionAsync(a, lunes.AddDays(24).AddHours(1).AddMinutes(30))).Id; // miércoles 19:30 local de la 4.ª semana
        var parcial = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, Recurrencia(F(lunes.AddDays(14)), F(lunes.AddDays(27)), ["Lunes", "Miercoles"]));
        Esperar(parcial, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.Contains($"sesión {chocante} ", parcial.Detalle!, StringComparison.Ordinal);
        Assert.Equal(5, await ContarSesionesAsync(a));

        // Independencia: editar una y cancelar otra no toca a las demás; la serie sigue agrupándolas.
        var huellaOtras = string.Join(";", await Task.WhenAll(ids.Skip(2).Select(async id => string.Join("|", (await FilaSesionAsync(id)).Values))));
        Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{ids[0]}", e.Docente01, Sesion(lunes.AddDays(1).AddHours(2), 60, "[QA] Solo esta")), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{ids[1]}/cancelar", e.Docente01), HttpStatusCode.OK);
        Assert.Equal(huellaOtras, string.Join(";", await Task.WhenAll(ids.Skip(2).Select(async id => string.Join("|", (await FilaSesionAsync(id)).Values)))));
        var editada = await e.PedirAsync("GET", $"/api/sesiones/{ids[0]}", e.Docente01);
        Assert.Equal(serieId, editada.Json.GetProperty("serieId").GetGuid());
        Assert.Equal("[QA] Solo esta", editada.Json.GetProperty("titulo").GetString());
        var serie = await e.PedirAsync("GET", $"/api/sesiones?serieId={serieId}", e.Admin);
        Assert.Equal(["Programada", "Cancelada", "Programada", "Programada"], serie.Json.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("estado").GetString()));

        // Con parámetros propios: todas personalizadas.
        var conParametros = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Admin, Recurrencia(F(lunes.AddDays(28)), F(lunes.AddDays(34)), ["Viernes", "Domingo"], "07:30", 45, tolerancia: 5));
        Esperar(conParametros, HttpStatusCode.Created);
        Assert.All(conParametros.Json.GetProperty("sesiones").EnumerateArray(), s =>
        {
            Assert.Equal((5, 75m, true), (s.GetProperty("toleranciaMinutos").GetInt32(), s.GetProperty("porcentajeMinimo").GetDecimal(), s.GetProperty("parametrosPersonalizados").GetBoolean()));
            Assert.EndsWith("T13:30:00Z", s.GetProperty("inicioProgramadoUtc").GetString(), StringComparison.Ordinal);
        });
        Assert.Equal(2, conParametros.Json.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Recurrencia_LimitesEnSusBordes_Validaciones_E_InicioEnPasado()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var lunes = SemanaAleatoria();
        var ruta = $"/api/asignaturas/{a}/sesiones/recurrentes";
        var d0 = F(lunes);

        // 183 días (fechaFin − fechaInicio + 1 = 183) con un día por semana → 201 (27 sesiones).
        var r183 = await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(d0, d0.AddDays(182), ["Lunes"], "06:00", 30));
        Esperar(r183, HttpStatusCode.Created);
        Assert.Equal(27, r183.Json.GetProperty("total").GetInt32());

        // 184 días → 400 (sin crear nada).
        var antes = await ContarSesionesAsync(a);
        var r184 = await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(d0, d0.AddDays(183), ["Martes"], "06:00", 30));
        Esperar(r184, HttpStatusCode.BadRequest);
        Assert.Contains(r184.Json.GetProperty("errors").EnumerateObject(), p => p.Name == "FechaFin");

        // Exactamente 100 sesiones → 201; 101 → 422 LIMITE_RECURRENCIA.
        var r100 = await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(d0, d0.AddDays(99), ["Lunes", "Martes", "Miercoles", "Jueves", "Viernes", "Sabado", "Domingo"], "09:00", 15));
        Esperar(r100, HttpStatusCode.Created);
        Assert.Equal(100, r100.Json.GetProperty("total").GetInt32());
        Assert.Equal(100, await ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones a JOIN academico.SesionesClase s ON s.Id = a.SesionClaseId WHERE s.SerieId = @s AND a.Accion = N'Creada'", ("@s", r100.Json.GetProperty("serieId").GetGuid())));

        // La misma serie de 100 repetida: 409 con como máximo 20 conflictos en el detail ("y 80 más"), sin duplicados.
        var rep100 = await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(d0, d0.AddDays(99), ["Lunes", "Martes", "Miercoles", "Jueves", "Viernes", "Sabado", "Domingo"], "09:00", 15));
        Esperar(rep100, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.Equal(20, System.Text.RegularExpressions.Regex.Count(rep100.Detalle!, " con sesión [0-9]+ "));
        Assert.Contains("; y 80 más.", rep100.Detalle!, StringComparison.Ordinal);

        // Auditoría global: entradas con la misma FechaUtc (una serie) ordenadas por Id descendente.
        var globales = (await e.PedirAsync("GET", $"/api/auditoria/sesiones?asignaturaId={a}&accion=Creada&tamano=100", e.Admin)).Json.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("fechaUtc").GetDateTime(), x.GetProperty("id").GetInt64())).ToList();
        Assert.Equal(100, globales.Count);
        Assert.Equal(globales.OrderByDescending(x => x.Item1).ThenByDescending(x => x.Item2).ToList(), globales);
        antes = await ContarSesionesAsync(a);
        Esperar(await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(d0, d0.AddDays(100), ["Lunes", "Martes", "Miercoles", "Jueves", "Viernes", "Sabado", "Domingo"], "11:00", 15)), HttpStatusCode.UnprocessableEntity, "LIMITE_RECURRENCIA");
        Assert.Equal(antes, await ContarSesionesAsync(a));

        // 0 sesiones → 400.
        var cero = await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(d0, d0.AddDays(1), ["Domingo"]));
        Esperar(cero, HttpStatusCode.BadRequest);

        // Validaciones de formato y de reglas (400), siempre sin crear nada.
        var malos = new object[]
        {
            Recurrencia(d0, d0.AddDays(7), ["lunes"]),
            Recurrencia(d0, d0.AddDays(7), ["Miércoles"]),
            Recurrencia(d0, d0.AddDays(7), ["Lunes", "Lunes"]),
            Recurrencia(d0, d0.AddDays(7), []),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], "24:00"),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], "7:00"),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], "19:60"),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], "19:00:00"),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], duracion: 14),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], duracion: 481),
            Recurrencia(d0.AddDays(7), d0, ["Lunes"]),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], tolerancia: 61),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], porcentaje: 100.5m),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], porcentaje: 75.555m),
            Recurrencia(d0, d0.AddDays(7), ["Lunes"], titulo: new string('t', 151)),
            $$"""{"titulo":"[QA] f","fechaInicio":"{{lunes:yyyy/MM/dd}}","fechaFin":"{{lunes.AddDays(7):yyyy-MM-dd}}","diasSemana":["Lunes"],"horaInicio":"19:00","duracionMinutos":60}""",
            $$"""{"titulo":"[QA] f","fechaInicio":"{{lunes:yyyy-MM-dd}}T00:00:00Z","fechaFin":"{{lunes.AddDays(7):yyyy-MM-dd}}","diasSemana":["Lunes"],"horaInicio":"19:00","duracionMinutos":60}""",
            $$"""{"titulo":"[QA] f","fechaInicio":"{{lunes:yyyy-MM-dd}}","fechaFin":"{{lunes.AddDays(7):yyyy-MM-dd}}","horaInicio":"19:00","duracionMinutos":60}""",
        };
        foreach (var malo in malos)
        {
            var r = await e.PedirAsync("POST", ruta, e.Admin, malo);
            Assert.True(r.Codigo == HttpStatusCode.BadRequest, $"{JsonSerializer.Serialize(malo)} → {r}");
        }

        Assert.Equal(antes, await ContarSesionesAsync(a));

        // 400 antes que 404; 404 antes que 422 (LIMITE_RECURRENCIA en una asignatura inexistente → 404).
        Esperar(await e.PedirAsync("POST", "/api/asignaturas/2147483647/sesiones/recurrentes", e.Admin, Recurrencia(d0, d0.AddDays(183), ["Lunes"])), HttpStatusCode.BadRequest);
        Esperar(await e.PedirAsync("POST", "/api/asignaturas/2147483647/sesiones/recurrentes", e.Admin, Recurrencia(d0, d0.AddDays(100), ["Lunes", "Martes", "Miercoles", "Jueves", "Viernes", "Sabado", "Domingo"])), HttpStatusCode.NotFound);

        // INICIO_EN_PASADO: con el reloj a mitad del rango, la primera ya pasó → 422 y no se crea ninguna.
        try
        {
            var futuro = lunes.AddDays(203); // lunes
            Reloj.Fijar(futuro.AddDays(2)); // miércoles 00:00Z: la 1.ª (martes 05:00Z) ya pasó, la 2.ª no
            antes = await ContarSesionesAsync(a);
            Esperar(await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(F(futuro), F(futuro.AddDays(13)), ["Lunes"], "23:00")), HttpStatusCode.UnprocessableEntity, "INICIO_EN_PASADO");
            Assert.Equal(antes, await ContarSesionesAsync(a));
        }
        finally
        {
            Reloj.Real();
        }

        Esperar(await e.PedirAsync("POST", ruta, e.Admin, Recurrencia(new DateOnly(2020, 1, 6), new DateOnly(2020, 1, 20), ["Lunes"])), HttpStatusCode.UnprocessableEntity, "INICIO_EN_PASADO");
    }

    // =====================================================================================================
    // 8. Conflictos de horario
    // =====================================================================================================

    [Theory]
    [InlineData("09:00", "10:00", false)] // fin == inicio de la existente: no choca
    [InlineData("11:00", "12:00", false)] // inicio == fin de la existente: no choca
    [InlineData("09:30", "10:30", true)] // parcial izquierda
    [InlineData("10:30", "11:30", true)] // parcial derecha
    [InlineData("10:15", "10:45", true)] // contenida
    [InlineData("09:00", "12:00", true)] // contiene
    [InlineData("10:00", "11:00", true)] // idéntica
    public async Task Conflictos_EntreAsignaturasDelMismoDocente_Bordes(string desde, string hasta, bool choca)
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var b = await e.AsignaturaAsync(e.DocenteId01);
        var c = await e.AsignaturaAsync(e.DocenteId02);
        var dia = SemanaAleatoria();
        var existente = (await e.CrearSesionAsync(a, dia.AddHours(10), 60)).Id;
        var ini = dia + TimeSpan.Parse(desde, CultureInfo.InvariantCulture);
        var fin = dia + TimeSpan.Parse(hasta, CultureInfo.InvariantCulture);
        var cuerpo = Sesion(ini, (int)(fin - ini).TotalMinutes);

        // Otra asignatura del MISMO docente.
        var r = await e.PedirAsync("POST", $"/api/asignaturas/{b}/sesiones", e.Docente01, cuerpo);
        if (choca)
        {
            Esperar(r, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
            Assert.Contains($"sesión {existente} ({J(dia.AddHours(10))} – {J(dia.AddHours(11))})", r.Detalle!, StringComparison.Ordinal);
            Assert.DoesNotContain("@", r.Detalle!, StringComparison.Ordinal);
            Assert.EndsWith(". Consulte las sesiones antes de reintentar.", r.Detalle!, StringComparison.Ordinal); // O6-1
            Assert.Equal(0, await ContarSesionesAsync(b));

            // La MISMA asignatura también choca (por la comprobación, antes que por el índice).
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, cuerpo), HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        }
        else
        {
            Esperar(r, HttpStatusCode.Created);
        }

        // Otro docente: nunca choca.
        Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{c}/sesiones", e.Docente02, cuerpo), HttpStatusCode.Created);

        // Edición: mover otra sesión al horario choca igual; moverse dentro de su propio horario no (se excluye a sí misma).
        // (En otro día, con su propia sesión existente [10:00, 11:00), para no chocar con la candidata ya creada.)
        var existente2 = (await e.CrearSesionAsync(a, dia.AddDays(2).AddHours(10), 60)).Id;
        var movible = (await e.CrearSesionAsync(b, dia.AddDays(3).AddHours(10), 60)).Id;
        var edicion = await e.PedirAsync("PUT", $"/api/sesiones/{movible}", e.Docente01, Sesion(ini.AddDays(2), (int)(fin - ini).TotalMinutes));
        Esperar(edicion, choca ? HttpStatusCode.Conflict : HttpStatusCode.OK, choca ? "CONFLICTO_HORARIO" : null);
        if (choca)
        {
            Assert.Contains($"sesión {existente2} ", edicion.Detalle!, StringComparison.Ordinal);
            Assert.Equal(dia.AddDays(3).AddHours(10), (DateTime)(await FilaSesionAsync(movible))["InicioProgramadoUtc"]!);
        }

        Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{existente}", e.Docente01, Sesion(dia.AddHours(10).AddMinutes(15), 60)), choca || desde != "11:00" ? HttpStatusCode.OK : HttpStatusCode.Conflict);

        // Una sesión cancelada no bloquea.
        if (choca)
        {
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{existente}/cancelar", e.Docente01), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{b}/sesiones", e.Docente01, cuerpo), HttpStatusCode.Created);
        }
    }

    // =====================================================================================================
    // 9. Parámetros de asistencia
    // =====================================================================================================

    [Fact]
    public async Task Parametros_PredeterminadosSeCopian_CambiarlosNoAlteraSesionesExistentes_YValidacion()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var ruta = $"/api/asignaturas/{a}/parametros-asistencia";

        var g = await e.PedirAsync("GET", ruta, e.Docente01);
        Esperar(g, HttpStatusCode.OK);
        Assert.Equal(["porcentajeMinimoPredeterminado", "toleranciaMinutosPredeterminada"], Claves(g.Json));
        Assert.Equal((10, 75m), (g.Json.GetProperty("toleranciaMinutosPredeterminada").GetInt32(), g.Json.GetProperty("porcentajeMinimoPredeterminado").GetDecimal()));

        var s1 = await e.CrearSesionAsync(a, semana.AddHours(14));
        var s1Personalizada = await e.CrearSesionAsync(a, semana.AddHours(16), tolerancia: 3, porcentaje: 60m);
        var filasAntes = string.Join("|", (await FilaSesionAsync(s1.Id)).Values) + string.Join("|", (await FilaSesionAsync(s1Personalizada.Id)).Values);

        var put = await e.PedirAsync("PUT", ruta, e.Admin, new { toleranciaMinutosPredeterminada = 15, porcentajeMinimoPredeterminado = 80.5m });
        Esperar(put, HttpStatusCode.OK);
        Assert.Equal((15, 80.5m), (put.Json.GetProperty("toleranciaMinutosPredeterminada").GetInt32(), put.Json.GetProperty("porcentajeMinimoPredeterminado").GetDecimal()));
        var asignatura = await e.PedirAsync("GET", $"/api/asignaturas/{a}", e.Admin);
        Assert.Equal((15, 80.5m), (asignatura.Json.GetProperty("toleranciaMinutosPredeterminada").GetInt32(), asignatura.Json.GetProperty("porcentajeMinimoPredeterminado").GetDecimal()));

        // Las sesiones existentes NO cambian (ni sus filas ni su auditoría).
        Assert.Equal(filasAntes, string.Join("|", (await FilaSesionAsync(s1.Id)).Values) + string.Join("|", (await FilaSesionAsync(s1Personalizada.Id)).Values));
        Assert.Equal(1, await ContarAuditoriaAsync(s1.Id));

        // Las nuevas copian los vigentes; las personalizadas mezclan.
        var s2 = await e.CrearSesionAsync(a, semana.AddDays(1).AddHours(14));
        Assert.Equal((15, 80.5m, false), (s2.Json.GetProperty("toleranciaMinutos").GetInt32(), s2.Json.GetProperty("porcentajeMinimo").GetDecimal(), s2.Json.GetProperty("parametrosPersonalizados").GetBoolean()));
        var s3 = await e.CrearSesionAsync(a, semana.AddDays(2).AddHours(14), tolerancia: 5);
        Assert.Equal((5, 80.5m, true), (s3.Json.GetProperty("toleranciaMinutos").GetInt32(), s3.Json.GetProperty("porcentajeMinimo").GetDecimal(), s3.Json.GetProperty("parametrosPersonalizados").GetBoolean()));
        var rec = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, Recurrencia(F(semana.AddDays(7)), F(semana.AddDays(13)), ["Martes"]));
        Assert.Equal((15, 80.5m), (rec.Json.GetProperty("sesiones")[0].GetProperty("toleranciaMinutos").GetInt32(), rec.Json.GetProperty("sesiones")[0].GetProperty("porcentajeMinimo").GetDecimal()));

        // Bordes válidos y validación (400), 404, y roles (solo Administrador).
        Esperar(await e.PedirAsync("PUT", ruta, e.Admin, new { toleranciaMinutosPredeterminada = 0, porcentajeMinimoPredeterminado = 0 }), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("PUT", ruta, e.Admin, new { toleranciaMinutosPredeterminada = 60, porcentajeMinimoPredeterminado = 100 }), HttpStatusCode.OK);
        foreach (var malo in new object[]
        {
            new { toleranciaMinutosPredeterminada = -1, porcentajeMinimoPredeterminado = 75 },
            new { toleranciaMinutosPredeterminada = 61, porcentajeMinimoPredeterminado = 75 },
            new { toleranciaMinutosPredeterminada = 10, porcentajeMinimoPredeterminado = 100.01m },
            new { toleranciaMinutosPredeterminada = 10, porcentajeMinimoPredeterminado = -0.01m },
            new { toleranciaMinutosPredeterminada = 10, porcentajeMinimoPredeterminado = 80.555m },
            new { toleranciaMinutosPredeterminada = 10 },
            new { porcentajeMinimoPredeterminado = 75 },
            "{}",
            "{\"toleranciaMinutosPredeterminada\":\"diez\",\"porcentajeMinimoPredeterminado\":75}",
        })
        {
            Esperar(await e.PedirAsync("PUT", ruta, e.Admin, malo), HttpStatusCode.BadRequest);
        }

        Esperar(await e.PedirAsync("PUT", ruta, e.Admin, "{\"toleranciaMinutosPredeterminada\":1,\"porcentajeMinimoPredeterminado\":1}", sinContentType: true), HttpStatusCode.UnsupportedMediaType);
        Esperar(await e.PedirAsync("PUT", "/api/asignaturas/2147483647/parametros-asistencia", e.Admin, new { toleranciaMinutosPredeterminada = 1, porcentajeMinimoPredeterminado = 1 }), HttpStatusCode.NotFound);
        Esperar(await e.PedirAsync("GET", "/api/asignaturas/2147483647/parametros-asistencia", e.Admin), HttpStatusCode.NotFound);
        Esperar(await e.PedirAsync("PUT", ruta, e.Docente01, new { toleranciaMinutosPredeterminada = 1, porcentajeMinimoPredeterminado = 1 }), HttpStatusCode.Forbidden);
        Esperar(await e.PedirAsync("GET", ruta, e.Docente02), HttpStatusCode.NotFound);
        var final = await e.PedirAsync("GET", ruta, e.Admin);
        Assert.Equal((60, 100m), (final.Json.GetProperty("toleranciaMinutosPredeterminada").GetInt32(), final.Json.GetProperty("porcentajeMinimoPredeterminado").GetDecimal()));

        // Las sesiones previas siguen intactas tras todos los cambios.
        Assert.Equal(filasAntes, string.Join("|", (await FilaSesionAsync(s1.Id)).Values) + string.Join("|", (await FilaSesionAsync(s1Personalizada.Id)).Values));
        Assert.Equal((15, 80.5m), ((int)(await FilaSesionAsync(s2.Id))["ToleranciaMinutos"]!, (decimal)(await FilaSesionAsync(s2.Id))["PorcentajeMinimo"]!));
    }

    // =====================================================================================================
    // 10. Auditoría: contenido y GET /api/auditoria/sesiones con filtros
    // =====================================================================================================

    [Fact]
    public async Task Auditoria_UnaEntradaPorOperacion_DtoSinDatosSensibles_YFiltrosGlobales()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var b = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var t = semana.AddHours(14);
        var r1 = semana.AddDays(-30);
        var r2 = r1.AddHours(1);
        var r3 = t.AddMinutes(-5);
        var r4 = t.AddMinutes(50);
        var r5 = t.AddMinutes(55);
        int s;
        int otra;
        try
        {
            Reloj.Fijar(r1);
            s = (await e.CrearSesionAsync(a, t, 60, e.Admin)).Id;
            Reloj.Fijar(r2);
            Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(t, 60, "[QA] Auditada")), HttpStatusCode.OK);
            Reloj.Fijar(r3);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.OK);
            Reloj.Fijar(r4);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Docente01), HttpStatusCode.OK);
            Reloj.Fijar(r1);
            otra = (await e.CrearSesionAsync(b, t.AddDays(1), 60, e.Docente01)).Id;
            Reloj.Fijar(r5);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{otra}/cancelar", e.Docente01, new { motivo = "Reunión de claustro" }), HttpStatusCode.OK);
        }
        finally
        {
            Reloj.Real();
        }

        // Por sesión: de la más antigua a la más reciente.
        var porSesion = await e.PedirAsync("GET", $"/api/sesiones/{s}/auditoria", e.Docente01);
        Esperar(porSesion, HttpStatusCode.OK);
        var entradas = porSesion.Json.EnumerateArray().ToList();
        Assert.Equal(["Creada", "Modificada", "Iniciada", "Finalizada"], entradas.Select(x => x.GetProperty("accion").GetString()));
        Assert.Equal([J(r1), J(r2), J(r3), J(r4)], entradas.Select(x => x.GetProperty("fechaUtc").GetString()));
        Assert.All(entradas, x =>
        {
            Assert.Equal(["accion", "detalle", "fechaUtc", "id", "sesionId", "usuario"], Claves(x));
            Assert.Equal(["id", "nombreCompleto", "rol"], Claves(x.GetProperty("usuario")));
            Assert.Equal(s, x.GetProperty("sesionId").GetInt32());
            Assert.Equal(JsonValueKind.Object, x.GetProperty("detalle").ValueKind);
        });
        Assert.Equal((e.AdminId, "Administrador"), (entradas[0].GetProperty("usuario").GetProperty("id").GetInt32(), entradas[0].GetProperty("usuario").GetProperty("rol").GetString()));
        Assert.Equal((e.UsuarioDocente01, "Docente"), (entradas[1].GetProperty("usuario").GetProperty("id").GetInt32(), entradas[1].GetProperty("usuario").GetProperty("rol").GetString()));
        Assert.Equal("[QA] Auditada", entradas[1].GetProperty("detalle").GetProperty("titulo").GetProperty("despues").GetString());
        Assert.Equal(J(r3), entradas[2].GetProperty("detalle").GetProperty("inicioRealUtc").GetString());
        Assert.Equal(J(r4), entradas[3].GetProperty("detalle").GetProperty("finRealUtc").GetString());
        SinDatosSensibles(porSesion.Texto);

        // En la base: el detalle tampoco contiene datos personales.
        foreach (var fila in await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Detalle FROM academico.AuditoriaSesiones WHERE SesionClaseId IN (@s, @o)", ("@s", s), ("@o", otra)))
        {
            SinDatosSensibles((string)fila["Detalle"]!);
        }

        // Global (solo Administrador): de la más reciente a la más antigua, con filtros.
        async Task<List<JsonElement>> Global(string consulta)
        {
            var r = await e.PedirAsync("GET", "/api/auditoria/sesiones?" + consulta, e.Admin);
            Esperar(r, HttpStatusCode.OK);
            SinDatosSensibles(r.Texto);
            return r.Json.GetProperty("items").EnumerateArray().ToList();
        }

        string Acciones(List<JsonElement> l) => string.Join(",", l.Select(x => x.GetProperty("accion").GetString()));
        var asig = $"asignaturaId={a}";
        Assert.Equal("Finalizada,Iniciada,Modificada,Creada", Acciones(await Global(asig)));
        Assert.Equal("Cancelada,Creada", Acciones(await Global($"asignaturaId={b}")));
        Assert.Equal("Finalizada,Iniciada,Modificada,Creada", Acciones(await Global($"sesionId={s}")));
        Assert.Equal("Modificada", Acciones(await Global($"{asig}&usuarioId={e.UsuarioDocente01}&accion=Modificada")));
        Assert.Equal("Creada", Acciones(await Global($"{asig}&usuarioId={e.AdminId}")));
        Assert.Equal("Iniciada", Acciones(await Global($"{asig}&accion=Iniciada")));
        var desde = Uri.EscapeDataString(Iso(r2));
        var hasta = Uri.EscapeDataString(Iso(r4));
        Assert.Equal("Iniciada,Modificada", Acciones(await Global($"{asig}&desde={desde}&hasta={hasta}"))); // desde ≤ fecha < hasta
        Assert.Empty(await Global($"{asig}&desde={hasta}&hasta={desde}"));
        Assert.Equal("Cancelada", Acciones(await Global($"sesionId={otra}&accion=Cancelada")));
        Assert.Equal("Reunión de claustro", (await Global($"sesionId={otra}&accion=Cancelada"))[0].GetProperty("detalle").GetProperty("motivo").GetString());
        var pagina = await e.PedirAsync("GET", $"/api/auditoria/sesiones?{asig}&tamano=3&pagina=2", e.Admin);
        Assert.Equal((4, 2, 3), (pagina.Json.GetProperty("total").GetInt32(), pagina.Json.GetProperty("pagina").GetInt32(), pagina.Json.GetProperty("tamano").GetInt32()));
        Assert.Equal("Creada", Acciones(pagina.Json.GetProperty("items").EnumerateArray().ToList()));

        foreach (var malo in new[] { "accion=iniciada", "accion=Procesada", "desde=2030-01-01T00:00:00", "sesionId=0", "usuarioId=-1", "tamano=101", "pagina=0" })
        {
            Esperar(await e.PedirAsync("GET", "/api/auditoria/sesiones?" + malo, e.Admin), HttpStatusCode.BadRequest);
        }

        Esperar(await e.PedirAsync("GET", "/api/auditoria/sesiones", e.Docente01), HttpStatusCode.Forbidden);
        Esperar(await e.PedirAsync("GET", "/api/auditoria/sesiones", null), HttpStatusCode.Unauthorized);

        // Las fechas de auditoría son UTC del servidor (aquí, las del reloj falso), nunca del cliente.
        Assert.Equal([r1, r2, r3, r4], (await AuditoriaAsync(s)).Select(x => (DateTime)x["FechaUtc"]!));
    }

    // =====================================================================================================
    // Configuración: zona horaria con horario de verano (HORA_LOCAL_INVALIDA) y anticipación de inicio
    // =====================================================================================================

    [Fact]
    public async Task Configuracion_ZonaConHorarioDeVerano_HoraLocalInvalida422_ConversionPorFecha_YAnticipacionConfigurable()
    {
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj, extra: new() { ["Sesiones:ZonaHoraria"] = "America/New_York", ["Sesiones:MinutosAnticipacionInicio"] = "15" });
        await using var e = await EscenarioSesiones.CrearAsync(factory);
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var ruta = $"/api/asignaturas/{a}/sesiones/recurrentes";

        // Hora inexistente (salto del 10 de marzo de 2030) y ambigua (3 de noviembre de 2030) → 422, sin crear nada.
        var inexistente = await e.PedirAsync("POST", ruta, e.Docente01, Recurrencia(new DateOnly(2030, 3, 3), new DateOnly(2030, 3, 16), ["Domingo"], "02:30", 60));
        Esperar(inexistente, HttpStatusCode.UnprocessableEntity, "HORA_LOCAL_INVALIDA");
        Assert.Contains("2030-03-10", inexistente.Detalle!, StringComparison.Ordinal);
        Esperar(await e.PedirAsync("POST", ruta, e.Docente01, Recurrencia(new DateOnly(2030, 11, 3), new DateOnly(2030, 11, 3), ["Domingo"], "01:30", 60)), HttpStatusCode.UnprocessableEntity, "HORA_LOCAL_INVALIDA");
        Assert.Equal(0, await ContarSesionesAsync(a));

        // La misma hora local da instantes UTC distintos antes y después del cambio de horario.
        var ok = await e.PedirAsync("POST", ruta, e.Docente01, Recurrencia(new DateOnly(2030, 3, 4), new DateOnly(2030, 3, 17), ["Lunes"], "19:00", 60));
        Esperar(ok, HttpStatusCode.Created);
        Assert.Equal(["2030-03-05T00:00:00Z", "2030-03-11T23:00:00Z"], ok.Json.GetProperty("sesiones").EnumerateArray().Select(s => s.GetProperty("inicioProgramadoUtc").GetString()));

        // Anticipación de 15 minutos: 1 tick antes → 422; en el borde → 200.
        var t = SemanaAleatoria().AddHours(14);
        var s = (await e.CrearSesionAsync(a, t, 60, e.Docente01)).Id;
        reloj.Fijar(t.AddMinutes(-15).AddTicks(-1));
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.UnprocessableEntity, "FUERA_DE_VENTANA");
        reloj.Fijar(t.AddMinutes(-15));
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.OK);
    }

    /// <summary>
    /// Limitación conocida (fuera de alcance): al reasignar una asignatura a otro docente, sus sesiones no se
    /// reasignan ni se revalidan. Las comprobaciones usan el docente ACTUAL. Precisión: el conflicto solo se evalúa
    /// si cambia el horario, así que una sesión que ya choca puede seguir editando su título.
    /// </summary>
    [Fact]
    public async Task LimitacionConocida_ReasignacionDeDocente_SoloSeEvaluanConflictosSiCambiaElHorario()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var c = await e.AsignaturaAsync(e.DocenteId02);
        var t = SemanaAleatoria().AddHours(14);
        var sa = (await e.CrearSesionAsync(a, t, 60)).Id;
        var sc = (await e.CrearSesionAsync(c, t, 60)).Id; // otro docente: no choca

        // Se reasigna C a docente01 (por el CRUD de asignaturas): ahora docente01 tiene dos sesiones solapadas.
        var codigoC = (await e.PedirAsync("GET", $"/api/asignaturas/{c}", e.Admin)).Json.GetProperty("codigo").GetString();
        Esperar(await e.PedirAsync("PUT", $"/api/asignaturas/{c}", e.Admin, new { codigo = codigoC, nombre = "[QA] Reasignada", seccion = "QA", periodo = "2030-I", docenteId = e.DocenteId01 }), HttpStatusCode.OK);

        // Solo el título: 200 (no se evalúan conflictos). Cambiar el horario sin salir del solapamiento: 409.
        Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{sc}", e.Docente01, Sesion(t, 60, "[QA] Solo título")), HttpStatusCode.OK);
        var r = await e.PedirAsync("PUT", $"/api/sesiones/{sc}", e.Docente01, Sesion(t.AddMinutes(10), 60, "[QA] Solo título"));
        Esperar(r, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.Contains($"sesión {sa} ", r.Detalle!, StringComparison.Ordinal);

        // docente02 ya no ve la sesión de C; la regla de "una sola en curso" usa el docente actual.
        Esperar(await e.PedirAsync("GET", $"/api/sesiones/{sc}", e.Docente02), HttpStatusCode.NotFound);
        try
        {
            Reloj.Fijar(t);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sa}/iniciar", e.Docente01), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sc}/iniciar", e.Docente01), HttpStatusCode.Conflict, "DOCENTE_CON_SESION_EN_CURSO");
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Logs_DeLasOperacionesDeSesiones_SinTokensCorreosNiHashes()
    {
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj);
        await using (var e = await EscenarioSesiones.CrearAsync(factory))
        {
            var a = await e.AsignaturaAsync(e.DocenteId01);
            var t = SemanaAleatoria().AddHours(14);
            var s = (await e.CrearSesionAsync(a, t, 60, e.Docente01)).Id;
            Esperar(await e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(t, 60, "[QA] Logs")), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, Recurrencia(F(t.AddDays(7)), F(t.AddDays(13)), ["Martes"])), HttpStatusCode.Created);
            reloj.Fijar(t);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Docente01), HttpStatusCode.OK);
            reloj.Real();
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t, 60)), HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        }

        var sesiones = factory.Logs.Entradas.Where(l => l.Categoria.StartsWith("AulaCheck.Application.Sesiones", StringComparison.Ordinal)).ToList();
        Assert.Contains(sesiones, l => l.EventoId == 6001);
        Assert.Contains(sesiones, l => l.EventoId == 6002);
        Assert.Contains(sesiones, l => l.EventoId == 6005);
        foreach (var l in factory.Logs.Entradas)
        {
            Assert.DoesNotContain("eyJ", l.TextoCompleto, StringComparison.Ordinal);
            Assert.DoesNotContain("Bearer ", l.TextoCompleto, StringComparison.Ordinal);
            Assert.DoesNotContain("AQAAAA", l.TextoCompleto, StringComparison.Ordinal);
            Assert.DoesNotContain(DemoPasswordParaBuscar, l.TextoCompleto, StringComparison.Ordinal);
        }

        Assert.All(sesiones, l => Assert.DoesNotContain("@", l.TextoCompleto, StringComparison.Ordinal));
    }

    private static readonly string DemoPasswordParaBuscar = AulaCheck.Infrastructure.Persistence.Seed.DemoDataSeeder.DemoPassword;

    // =====================================================================================================
    // 12. Persistencia: una nueva instancia de la API lee lo guardado
    // =====================================================================================================

    [Fact]
    public async Task Persistencia_UnaNuevaInstanciaDeLaApiLeeLoGuardado()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var s = await e.CrearSesionAsync(a, semana.AddHours(14), 75, tolerancia: 7, porcentaje: 66.67m);
        var serie = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Admin, Recurrencia(F(semana.AddDays(7)), F(semana.AddDays(13)), ["Jueves"]));
        var aud = await e.PedirAsync("GET", $"/api/sesiones/{s.Id}/auditoria", e.Admin);

        await using var otra = new SesionesE2EFactory(new RelojFalso());
        using var client = otra.CreateClient();
        var leida = await SesionesE2E.PedirAsync(client, "GET", $"/api/sesiones/{s.Id}", e.Admin);
        Esperar(leida, HttpStatusCode.OK);
        Assert.Equal(s.Texto, leida.Texto);
        Assert.Equal(aud.Texto, (await SesionesE2E.PedirAsync(client, "GET", $"/api/sesiones/{s.Id}/auditoria", e.Admin)).Texto);
        var porSerie = await SesionesE2E.PedirAsync(client, "GET", $"/api/sesiones?serieId={serie.Json.GetProperty("serieId").GetGuid()}", e.Admin);
        Assert.Equal(serie.Json.GetProperty("sesiones").GetRawText(), porSerie.Json.GetProperty("items").GetRawText());
    }

    // =====================================================================================================
    // 13. Compatibilidad con CanvasSimulator
    // =====================================================================================================

    [Fact]
    public async Task Canvas_SesionesEnDemoIs1_LaSincronizacionSigueFuncionando_YDeleteDeAsignaturaConSesiones409()
    {
        var lineaCanvas = await CanvasE2E.TomarLineaBaseAsync();
        Assert.True(lineaCanvas.Sincronizado, "Se esperaba AulaCheckDB con 2026-III sincronizado (DEMO-IS1 importada).");
        try
        {
            await using var e = await EscenarioAsync();
            var is1 = (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.Asignaturas WHERE Codigo = @c AND Seccion = N'DEMO'", ("@c", CodigoDemoIs1)))["Id"]!;
            Assert.Equal(e.DocenteId02, (int)(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT DocenteId FROM academico.Asignaturas WHERE Id = @a", ("@a", is1)))[0]["DocenteId"]!);
            var huellaIs1 = string.Join("|", (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT * FROM academico.Asignaturas WHERE Id = @a", ("@a", is1)))[0].Values);
            var semana = SemanaAleatoria();

            // docente02 crea sesiones (individual y recurrente) en la asignatura importada; docente01 no puede.
            var s = await e.CrearSesionAsync(is1, semana.AddHours(14), token: e.Docente02);
            Assert.Equal(CodigoDemoIs1, s.Json.GetProperty("asignatura").GetProperty("codigo").GetString());
            Assert.Equal((10, 75m), (s.Json.GetProperty("toleranciaMinutos").GetInt32(), s.Json.GetProperty("porcentajeMinimo").GetDecimal()));
            var serie = await e.PedirAsync("POST", $"/api/asignaturas/{is1}/sesiones/recurrentes", e.Docente02, Recurrencia(F(semana.AddDays(7)), F(semana.AddDays(20)), ["Martes", "Jueves"], "18:00", 120));
            Esperar(serie, HttpStatusCode.Created);
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{is1}/sesiones", e.Docente01, Sesion(semana.AddDays(1))), HttpStatusCode.NotFound);
            var listado = await e.PedirAsync("GET", $"/api/sesiones?asignaturaId={is1}", e.Docente02);
            Assert.Equal(5, listado.Json.GetProperty("total").GetInt32());
            var filasSesiones = await AulaCheckDbE2EFixture.ConsultarAsync("SELECT * FROM academico.SesionesClase WHERE AsignaturaId = @a ORDER BY Id", ("@a", is1));
            var huellaSesiones = string.Join(";", filasSesiones.Select(f => string.Join("|", f.Values)));

            // La sincronización de la Fase 5 sigue funcionando con sesiones existentes (idempotente: solo la bitácora).
            var sinc = await CanvasE2E.PostAsync(e.Client, e.Admin);
            Assert.True(sinc.Codigo is HttpStatusCode.Created or HttpStatusCode.OK, $"Sincronización: {(int)sinc.Codigo} {sinc.Texto}");
            Assert.Equal("Exitosa", sinc.Json.GetProperty("resultado").GetString());
            Assert.Equal(huellaSesiones, string.Join(";", (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT * FROM academico.SesionesClase WHERE AsignaturaId = @a ORDER BY Id", ("@a", is1))).Select(f => string.Join("|", f.Values))));
            Assert.Equal(huellaIs1, string.Join("|", (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT * FROM academico.Asignaturas WHERE Id = @a", ("@a", is1)))[0].Values));

            // DELETE de una asignatura con sesiones → 409 (incluso si solo tiene canceladas); sin sesiones → 204.
            var qa = await e.AsignaturaAsync(e.DocenteId01);
            var sq = (await e.CrearSesionAsync(qa, semana.AddDays(2).AddHours(9))).Id;
            var del = await e.PedirAsync("DELETE", $"/api/asignaturas/{qa}", e.Admin);
            Esperar(del, HttpStatusCode.Conflict);
            Assert.Contains("sesiones", del.Detalle!, StringComparison.OrdinalIgnoreCase);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sq}/cancelar", e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("DELETE", $"/api/asignaturas/{qa}", e.Admin), HttpStatusCode.Conflict);
            var vacia = await e.AsignaturaAsync(e.DocenteId01);
            Esperar(await e.PedirAsync("DELETE", $"/api/asignaturas/{vacia}", e.Admin), HttpStatusCode.NoContent);
        }
        finally
        {
            await CanvasE2E.LimpiarAsync(lineaCanvas);
            await CanvasE2E.VerificarIntegridadAsync(lineaCanvas);
        }
    }
}
