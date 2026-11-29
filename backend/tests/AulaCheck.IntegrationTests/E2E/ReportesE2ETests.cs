using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.IntegrationTests.Soporte;
using Xunit.Abstractions;
using static AulaCheck.IntegrationTests.E2E.SesionesE2E;
using static AulaCheck.IntegrationTests.E2E.ZoomE2E;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Fase 9, "pruebas con datos conocidos" contra AulaCheckDB: una asignatura [QA] con 5 sesiones PROCESADAS por el
/// pipeline real (ingesta SIMULADA de Zoom → motor → ajuste manual) y 1 Finalizada sin procesar; se comprueban las
/// cifras exactas, los filtros, los CSV, el historial, el resumen del estudiante, la validación, los permisos y la
/// compatibilidad con los datos demo y de CanvasSimulator.
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class ReportesE2ETests(AulaCheckDbE2EFixture fixture, SesionesE2EContexto ctx, ITestOutputHelper output) : IClassFixture<SesionesE2EContexto>
{
    private readonly AulaCheckDbE2EFixture _fixture = fixture;

    private RelojFalso Reloj => ctx.Reloj;

    private sealed record Csv(HttpStatusCode Codigo, byte[] Bytes, string Texto, string? TipoContenido, string? Archivo, string? Disposicion);

    private static async Task<Csv> CsvAsync(HttpClient client, string ruta, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ruta);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var r = await client.SendAsync(request);
        var bytes = await r.Content.ReadAsByteArrayAsync();
        var texto = bytes.Length >= 3 && bytes[0] == 0xEF ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3) : Encoding.UTF8.GetString(bytes);
        return new Csv(r.StatusCode, bytes, texto, r.Content.Headers.ContentType?.ToString(), r.Content.Headers.ContentDisposition?.FileName?.Trim('"'), r.Content.Headers.ContentDisposition?.ToString());
    }

    private static string Fila(JsonElement e)
        => string.Join("|", "sesiones,presentes,tardes,ausentes,justificados,porcentajeAsistencia,porcentajeAsistenciaConJustificados,promedioConexion,minutosConectados,enRiesgo".Split(',')
            .Select(p => e.GetProperty(p).ValueKind == JsonValueKind.Number ? e.GetProperty(p).GetRawText() : e.GetProperty(p).ToString()));

    /// <summary>Datos conocidos (sesiones de 100 min, tolerancia 10, mínimo 75 %).</summary>
    private sealed record Datos(int AsignaturaId, int OtraAsignatura, IReadOnlyList<EstudianteZoomQa> E, IReadOnlyList<SesionZoomQa> X, SesionZoomQa NoProcesada, int UsuarioS1, string TokenS1);

    /// <summary>
    /// Matriz de conexiones (minutos [entrada, salida]) por sesión y estudiante S1..S4 (null = sin conexión):
    /// <list type="bullet">
    /// <item>X1: S1 [0-100] P · S2 [20-100] T · S3 [0-50] A · S4 [0-100] P</item>
    /// <item>X2: S1 P · S2 P · S3 sin conexión → ajuste manual Justificado · S4 [0-70] A</item>
    /// <item>X3: S1 P · S2 [0-60] A · S3 P · S4 [15-100] T</item>
    /// <item>X4: S1 P · S2 P · S3 [0-10] A · S4 P</item>
    /// <item>X5: S1 P · S2 P · S3 sin conexión A · S4 P</item>
    /// <item>X6: Finalizada SIN procesar (S1..S4 conectados): no cuenta.</item>
    /// </list>
    /// Después se retira la matrícula de S4 (su historial se conserva, <c>matriculaActiva = false</c>).
    /// </summary>
    private async Task<Datos> PrepararDatosAsync(EscenarioSesiones e)
    {
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var otra = await e.AsignaturaAsync(e.DocenteId01); // matrícula activa sin sesiones (para me/resumen)
        var (usuarioS1, fichaS1, tokenS1) = await e.EstudianteAsync(a);
        Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{otra}/matriculas", e.Admin, new { estudianteId = fichaS1 }), HttpStatusCode.Created);
        var emailS1 = (string)(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT NumeroCuenta, EmailInstitucional FROM academico.Estudiantes WHERE Id = @e", ("@e", fichaS1)))[0]["EmailInstitucional"]!;
        var cuentaS1 = (string)(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT NumeroCuenta FROM academico.Estudiantes WHERE Id = @e", ("@e", fichaS1)))[0]["NumeroCuenta"]!;
        var sufijo = Sufijo();
        var est = new List<EstudianteZoomQa> { new(fichaS1, cuentaS1, emailS1) };
        for (var i = 2; i <= 4; i++)
        {
            est.Add(await FichaAsync(e, a, $"QA-{sufijo}-{i}"));
        }

        (double, double)?[][] matriz =
        [
            [(0, 100), (20, 100), (0, 50), (0, 100)],
            [(0, 100), (0, 100), null, (0, 70)],
            [(0, 100), (0, 60), (0, 100), (15, 100)],
            [(0, 100), (0, 100), (0, 10), (0, 100)],
            [(0, 100), (0, 100), null, (0, 100)],
            [(0, 100), (0, 100), (0, 100), (0, 100)],
        ];
        var t0 = SemanaAleatoria().AddHours(14);
        var sesiones = new List<SesionZoomQa>();
        for (var k = 0; k < 6; k++)
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 0, minutos: 100, asignaturaId: a, inicio: t0.AddDays(k));
            s = s with { Estudiantes = est };
            var eventos = new List<object>();
            for (var j = 0; j < 4; j++)
            {
                if (matriz[k][j] is { } m)
                {
                    eventos.Add(In($"P{j + 1}", s.Inicio.AddMinutes(m.Item1), est[j].Email));
                    eventos.Add(Out($"P{j + 1}", s.Inicio.AddMinutes(m.Item2), est[j].Email));
                }
            }

            Esperar(await IngerirAsync(e, s.IdReunion, [.. eventos]), HttpStatusCode.OK);
            if (k < 5)
            {
                Reloj.Fijar(s.Fin!.Value.AddMinutes(15));
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/asistencia/procesar", e.Admin), HttpStatusCode.OK);
            }

            sesiones.Add(s);
        }

        Esperar(await e.PedirAsync("PATCH", $"/api/sesiones/{sesiones[1].SesionId}/asistencia/{est[2].Id}", e.Docente01, new { estado = "Justificado", motivo = "Motivo privado QA, no debe exportarse" }), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("PATCH", $"/api/asignaturas/{a}/matriculas/{est[3].Id}", e.Admin, new { estado = "Retirada" }), HttpStatusCode.OK);
        Reloj.Real();
        return new Datos(a, otra, est, sesiones.Take(5).ToList(), sesiones[5], usuarioS1, tokenS1);
    }

    // =====================================================================================================
    // 1-2. Datos conocidos: cifras exactas, riesgo en el borde, filtros y CSV
    // =====================================================================================================

    [Fact]
    public async Task DatosConocidos_CifrasExactas_RiesgoEnElBorde_Filtros_YCsvQueCoincideConElJson()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var d = await PrepararDatosAsync(e);
            var r = await e.PedirAsync("GET", $"/api/asignaturas/{d.AsignaturaId}/reportes/asistencia", e.Docente01);
            Esperar(r, HttpStatusCode.OK);
            output.WriteLine(r.Texto);

            // Sesiones: solo las 5 procesadas (la 6.ª, Finalizada sin procesar, no cuenta), en orden de inicio real.
            var sesiones = r.Json.GetProperty("sesiones").EnumerateArray().ToList();
            Assert.Equal(d.X.Select(x => x.SesionId), sesiones.Select(s => s.GetProperty("sesionId").GetInt32()));
            Assert.Equal(
                ["4|2|1|1|0|75.00", "4|2|0|1|1|50.00", "4|2|1|1|0|75.00", "4|3|0|1|0|75.00", "4|3|0|1|0|75.00"],
                sesiones.Select(s => $"{s.GetProperty("total").GetInt32()}|{s.GetProperty("presentes").GetInt32()}|{s.GetProperty("tardes").GetInt32()}|{s.GetProperty("ausentes").GetInt32()}|{s.GetProperty("justificados").GetInt32()}|{s.GetProperty("porcentajeAsistencia").GetRawText()}"));

            // Estudiantes (orden por número de cuenta): cifras exactas; 80,00 % NO está en riesgo; S4 retirado sigue.
            var estudiantes = r.Json.GetProperty("estudiantes").EnumerateArray().ToDictionary(x => x.GetProperty("estudianteId").GetInt32());
            Assert.Equal(4, estudiantes.Count);
            Assert.Equal("5|5|0|0|0|100.00|100.00|100.00|500.00|False", Fila(estudiantes[d.E[0].Id]));
            Assert.Equal("5|3|1|1|0|80.00|80.00|88.00|440.00|False", Fila(estudiantes[d.E[1].Id])); // borde: no en riesgo
            Assert.Equal("5|1|0|3|1|20.00|40.00|32.00|160.00|True", Fila(estudiantes[d.E[2].Id]));
            Assert.Equal("5|3|1|1|0|80.00|80.00|91.00|455.00|False", Fila(estudiantes[d.E[3].Id]));
            Assert.False(estudiantes[d.E[3].Id].GetProperty("matriculaActiva").GetBoolean());
            Assert.True(estudiantes[d.E[0].Id].GetProperty("matriculaActiva").GetBoolean());
            var cuentas = r.Json.GetProperty("estudiantes").EnumerateArray().Select(x => x.GetProperty("numeroCuenta").GetString()!).ToList();
            Assert.Equal(cuentas.Order(StringComparer.Ordinal), cuentas);

            var tot = r.Json.GetProperty("totales");
            Assert.Equal("5|20|12|2|5|1|70.00|1", $"{tot.GetProperty("sesiones").GetInt32()}|{tot.GetProperty("registros").GetInt32()}|{tot.GetProperty("presentes").GetInt32()}|{tot.GetProperty("tardes").GetInt32()}|{tot.GetProperty("ausentes").GetInt32()}|{tot.GetProperty("justificados").GetInt32()}|{tot.GetProperty("porcentajeAsistencia").GetRawText()}|{tot.GetProperty("estudiantesEnRiesgo").GetInt32()}");
            Assert.Equal(("80.00", JsonValueKind.Null, JsonValueKind.Null), (r.Json.GetProperty("umbralRiesgo").GetRawText(), r.Json.GetProperty("desde").ValueKind, r.Json.GetProperty("hasta").ValueKind));
            Assert.DoesNotContain("@", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("Motivo privado", r.Texto, StringComparison.Ordinal);

            // Filtro desde ≤ inicio < hasta, en sus bordes exactos: X2 y X3 (no X4).
            var desde = Uri.EscapeDataString(Iso(d.X[1].Inicio));
            var hasta = Uri.EscapeDataString(Iso(d.X[3].Inicio));
            var f = await e.PedirAsync("GET", $"/api/asignaturas/{d.AsignaturaId}/reportes/asistencia?desde={desde}&hasta={hasta}", e.Admin);
            Esperar(f, HttpStatusCode.OK);
            Assert.Equal([d.X[1].SesionId, d.X[2].SesionId], f.Json.GetProperty("sesiones").EnumerateArray().Select(s => s.GetProperty("sesionId").GetInt32()));
            Assert.Equal("2|8", $"{f.Json.GetProperty("totales").GetProperty("sesiones").GetInt32()}|{f.Json.GetProperty("totales").GetProperty("registros").GetInt32()}");
            Assert.Equal(d.X[1].Inicio, f.Json.GetProperty("desde").Utc());
            var unTick = Uri.EscapeDataString(Iso(d.X[1].Inicio.AddTicks(1)));
            Assert.Equal([d.X[2].SesionId], (await e.PedirAsync("GET", $"/api/asignaturas/{d.AsignaturaId}/reportes/asistencia?desde={unTick}&hasta={hasta}", e.Admin)).Json.GetProperty("sesiones").EnumerateArray().Select(s => s.GetProperty("sesionId").GetInt32()));
            Assert.Equal(3, (await e.PedirAsync("GET", $"/api/asignaturas/{d.AsignaturaId}/reportes/asistencia?desde={Uri.EscapeDataString(Iso(d.X[2].Inicio))}", e.Admin)).Json.GetProperty("totales").GetProperty("sesiones").GetInt32()); // un solo límite

            // CSV de la asignatura: BOM, CRLF, encabezados exactos, coincide con el JSON, sin correos ni motivos.
            var csv = await CsvAsync(e.Client, $"/api/asignaturas/{d.AsignaturaId}/reportes/asistencia.csv", e.Docente01);
            Assert.Equal(HttpStatusCode.OK, csv.Codigo);
            Assert.Equal([0xEF, 0xBB, 0xBF], csv.Bytes[..3]);
            Assert.Equal("text/csv; charset=utf-8", csv.TipoContenido);
            Assert.Equal($"asistencia-asignatura-{d.AsignaturaId}.csv", csv.Archivo);
            Assert.StartsWith("attachment", csv.Disposicion, StringComparison.Ordinal);
            Assert.All(csv.Disposicion!, c => Assert.True(c < 128, csv.Disposicion));
            var lineas = csv.Texto.Split("\r\n");
            Assert.Equal(string.Empty, lineas[^1]);
            Assert.DoesNotContain('\n', csv.Texto.Replace("\r\n", string.Empty, StringComparison.Ordinal));
            Assert.Equal("\"NumeroCuenta\",\"NombreCompleto\",\"MatriculaActiva\",\"Sesiones\",\"Presentes\",\"Tardes\",\"Ausentes\",\"Justificados\",\"PorcentajeAsistencia\",\"PorcentajeConJustificados\",\"PromedioConexion\",\"MinutosConectados\",\"EnRiesgo\"", lineas[0]);
            Assert.Equal(5, lineas.Length - 1);
            var s2 = r.Json.GetProperty("estudiantes").EnumerateArray().Single(x => x.GetProperty("estudianteId").GetInt32() == d.E[1].Id);
            Assert.Contains($"\"{s2.GetProperty("numeroCuenta").GetString()}\",\"{s2.GetProperty("nombreCompleto").GetString()}\",true,5,3,1,1,0,80.00,80.00,88.00,440.00,false", lineas);
            Assert.Contains(lineas, l => l.EndsWith(",5,3,1,1,0,80.00,80.00,91.00,455.00,false", StringComparison.Ordinal) && l.Contains(",false,5,", StringComparison.Ordinal)); // S4 retirado
            Assert.DoesNotContain("@", csv.Texto, StringComparison.Ordinal);

            // CSV de una sesión: encabezados exactos, nombre con la fecha del inicio real, sin el motivo; fechas con Z.
            var cs = await CsvAsync(e.Client, $"/api/sesiones/{d.X[1].SesionId}/asistencia.csv", e.Docente01);
            Assert.Equal(HttpStatusCode.OK, cs.Codigo);
            Assert.Equal($"asistencia-sesion-{d.X[1].SesionId}-{d.X[1].Inicio:yyyyMMdd}.csv", cs.Archivo);
            var ls = cs.Texto.Split("\r\n");
            Assert.Equal("\"SesionClaseId\",\"CodigoAsignatura\",\"Seccion\",\"Periodo\",\"FechaClase\",\"NumeroCuenta\",\"NombreCompleto\",\"Estado\",\"PrimeraEntradaUtc\",\"UltimaSalidaUtc\",\"MinutosConectado\",\"PorcentajeConexion\",\"Reconexiones\",\"AjusteManual\",\"Explicacion\"", ls[0]);
            // Cada fila lleva primero el id de la sesion y la fecha de la clase (AAAA-MM-DD) y es una fila por matriculado.
            Assert.All(ls.Skip(1).Where(l => l.Length > 0), l => Assert.StartsWith($"{d.X[1].SesionId},", l, StringComparison.Ordinal));
            Assert.Contains(ls, l => l.Contains($",\"Presente\",{d.X[1].Inicio:yyyy-MM-dd'T'HH:mm:ss}Z,{d.X[1].Inicio.AddMinutes(100):yyyy-MM-dd'T'HH:mm:ss}Z,100.00,100.00,0,false,", StringComparison.Ordinal));
            Assert.Contains(ls, l => l.Contains(",\"Justificado\",,,0.00,0.00,0,true,\"Estado ajustado manualmente a Justificado.", StringComparison.Ordinal));
            Assert.DoesNotContain("Motivo privado", cs.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("@", cs.Texto, StringComparison.Ordinal);

            // Sesión sin procesar: 422 SESION_NO_PROCESADA.
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{d.NoProcesada.SesionId}/asistencia.csv", e.Admin), HttpStatusCode.UnprocessableEntity, "SESION_NO_PROCESADA");
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 3-4. Historial y resumen del estudiante; inyección de fórmulas en el CSV del historial
    // =====================================================================================================

    [Fact]
    public async Task Historial_Docente_Admin_Ajeno_MiResumen_YCsvConEscapeEInyeccion()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var d = await PrepararDatosAsync(e);
            var s3 = d.E[2].Id;

            // Título hostil en una sesión procesada (fórmula, coma, comillas, salto de línea y acentos).
            const string Hostil = "=HYPERLINK(\"http://x\",\"clic\"), línea\nsegunda ñ";
            Assert.Equal(1, await CanvasE2E.EjecutarAsync("UPDATE academico.SesionesClase SET Titulo = @t WHERE Id = @s AND Id > @m", ("@t", Hostil), ("@s", d.X[0].SesionId), ("@m", e.Base.MaxSesion)));

            var h = await e.PedirAsync("GET", $"/api/estudiantes/{s3}/historial-asistencia", e.Docente01);
            Esperar(h, HttpStatusCode.OK);
            Assert.Equal(5, h.Json.GetProperty("registros").GetArrayLength()); // la no procesada no aparece
            var pa = Assert.Single(h.Json.GetProperty("porAsignatura").EnumerateArray());
            Assert.Equal("5|1|0|3|1|20.00|40.00|32.00|160.00|True", Fila(pa.GetProperty("indicadores")));
            Assert.True(pa.GetProperty("indicadores").GetProperty("matriculaActiva").GetBoolean());
            Assert.Equal(d.X.Select(x => x.SesionId), h.Json.GetProperty("registros").EnumerateArray().Select(x => x.GetProperty("sesionId").GetInt32()));
            Assert.DoesNotContain("Motivo privado", h.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("@", h.Texto, StringComparison.Ordinal);

            // Historial del retirado (S4): conserva sus filas; matriculaActiva = false.
            var h4 = await e.PedirAsync("GET", $"/api/estudiantes/{d.E[3].Id}/historial-asistencia", e.Admin);
            Assert.False(h4.Json.GetProperty("porAsignatura")[0].GetProperty("indicadores").GetProperty("matriculaActiva").GetBoolean());

            // CSV del historial: encabezados, código de la asignatura y título escapado y protegido.
            var csv = await CsvAsync(e.Client, $"/api/estudiantes/{s3}/historial-asistencia.csv?asignaturaId={d.AsignaturaId}", e.Docente01);
            Assert.Equal(HttpStatusCode.OK, csv.Codigo);
            Assert.Equal($"historial-asistencia-estudiante-{s3}.csv", csv.Archivo);
            Assert.StartsWith("\"Asignatura\",\"Sesion\",\"InicioRealUtc\",\"Estado\",\"PorcentajeConexion\",\"MinutosConectado\",\"AjusteManual\",\"Explicacion\"\r\n", csv.Texto, StringComparison.Ordinal);
            Assert.Contains("\"'=HYPERLINK(\"\"http://x\"\",\"\"clic\"\"), línea\nsegunda ñ\"", csv.Texto, StringComparison.Ordinal);
            Assert.Contains($",{d.X[0].Inicio:yyyy-MM-dd'T'HH:mm:ss}Z,\"Ausente\",50.00,50.00,false,", csv.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("Motivo privado", csv.Texto, StringComparison.Ordinal);

            // Docente ajeno → 404; asignaturaId ajeno → 404; estudiante inexistente → 404; Administrador sin filas → 200 vacío.
            Esperar(await e.PedirAsync("GET", $"/api/estudiantes/{s3}/historial-asistencia", e.Docente02), HttpStatusCode.NotFound);
            var ajena = await e.AsignaturaAsync(e.DocenteId02);
            Esperar(await e.PedirAsync("GET", $"/api/estudiantes/{s3}/historial-asistencia?asignaturaId={ajena}", e.Docente01), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/2147483647/historial-asistencia", e.Admin), HttpStatusCode.NotFound);
            var sinFilas = await FichaAsync(e, ajena, $"QA-{Sufijo()}-Z");
            var vacio = await e.PedirAsync("GET", $"/api/estudiantes/{sinFilas.Id}/historial-asistencia", e.Admin);
            Esperar(vacio, HttpStatusCode.OK);
            Assert.Equal((0, 0), (vacio.Json.GetProperty("registros").GetArrayLength(), vacio.Json.GetProperty("porAsignatura").GetArrayLength()));
            Esperar(await e.PedirAsync("GET", $"/api/estudiantes/{sinFilas.Id}/historial-asistencia", e.Docente01), HttpStatusCode.NotFound);

            // me/resumen-asistencia: solo lo propio; la asignatura activa con 0 sesiones aparece; orden por código.
            var mio = await e.PedirAsync("GET", "/api/estudiantes/me/resumen-asistencia", d.TokenS1);
            Esperar(mio, HttpStatusCode.OK);
            var items = mio.Json.EnumerateArray().ToDictionary(x => x.GetProperty("asignatura").GetProperty("id").GetInt32());
            Assert.Equal(2, items.Count);
            Assert.Equal("5|5|0|0|0|100.00|100.00|False", $"{items[d.AsignaturaId].GetProperty("sesiones").GetInt32()}|{items[d.AsignaturaId].GetProperty("presentes").GetInt32()}|{items[d.AsignaturaId].GetProperty("tardes").GetInt32()}|{items[d.AsignaturaId].GetProperty("ausentes").GetInt32()}|{items[d.AsignaturaId].GetProperty("justificados").GetInt32()}|{items[d.AsignaturaId].GetProperty("porcentajeAsistencia").GetRawText()}|{items[d.AsignaturaId].GetProperty("porcentajeAsistenciaConJustificados").GetRawText()}|{items[d.AsignaturaId].GetProperty("enRiesgo")}");
            Assert.Equal("0|0.00|False", $"{items[d.OtraAsignatura].GetProperty("sesiones").GetInt32()}|{items[d.OtraAsignatura].GetProperty("porcentajeAsistencia").GetRawText()}|{items[d.OtraAsignatura].GetProperty("enRiesgo")}");
            var codigos = mio.Json.EnumerateArray().Select(x => x.GetProperty("asignatura").GetProperty("codigo").GetString()!).ToList();
            Assert.Equal(codigos.Order(StringComparer.Ordinal), codigos);
            var (_, sinFicha) = await e.UsuarioAsync(AulaCheck.Domain.Enums.RolUsuario.Estudiante);
            Assert.Equal(0, (await e.PedirAsync("GET", "/api/estudiantes/me/resumen-asistencia", sinFicha)).Json.GetArrayLength());

            // Validación del rango: 366 días exactos OK; +1 s → 400; desde > hasta → 400; sin zona → 400.
            string Q(DateTime x) => Uri.EscapeDataString(Iso(x));
            var baseT = d.X[0].Inicio;
            Esperar(await e.PedirAsync("GET", $"/api/estudiantes/me/resumen-asistencia?desde={Q(baseT)}&hasta={Q(baseT.AddDays(366))}", d.TokenS1), HttpStatusCode.OK);
            foreach (var ruta in new[] { $"/api/asignaturas/{d.AsignaturaId}/reportes/asistencia", $"/api/asignaturas/{d.AsignaturaId}/reportes/asistencia.csv", $"/api/estudiantes/{s3}/historial-asistencia", $"/api/estudiantes/{s3}/historial-asistencia.csv" })
            {
                Esperar(await e.PedirAsync("GET", $"{ruta}?desde={Q(baseT)}&hasta={Q(baseT.AddDays(366))}", e.Admin), HttpStatusCode.OK);
                Esperar(await e.PedirAsync("GET", $"{ruta}?desde={Q(baseT)}&hasta={Q(baseT.AddDays(366).AddSeconds(1))}", e.Admin), HttpStatusCode.BadRequest);
                Esperar(await e.PedirAsync("GET", $"{ruta}?desde={Q(baseT.AddSeconds(1))}&hasta={Q(baseT)}", e.Admin), HttpStatusCode.BadRequest);
                Esperar(await e.PedirAsync("GET", $"{ruta}?desde=2031-01-01T00:00:00", e.Admin), HttpStatusCode.BadRequest);
            }

            Esperar(await e.PedirAsync("GET", $"/api/estudiantes/me/resumen-asistencia?hasta=2031-01-01", d.TokenS1), HttpStatusCode.BadRequest);
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 5. Permisos con tokens reales (docente ajeno 404, Estudiante 403, anónimo 401, token revocado 401)
    // =====================================================================================================

    [Fact]
    public async Task Permisos_DocenteAjeno404_Estudiante403_Anonimo401_TokenRevocado401()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 1);
            Reloj.Fijar(s.Fin!.Value.AddMinutes(15));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/asistencia/procesar", e.Admin), HttpStatusCode.OK);
            Reloj.Real();
            var (_, _, estudiante) = await e.EstudianteAsync(s.AsignaturaId);
            var rutas = new[]
            {
                $"/api/asignaturas/{s.AsignaturaId}/reportes/asistencia", $"/api/asignaturas/{s.AsignaturaId}/reportes/asistencia.csv",
                $"/api/sesiones/{s.SesionId}/asistencia.csv", $"/api/estudiantes/{s.Estudiantes[0].Id}/historial-asistencia",
                $"/api/estudiantes/{s.Estudiantes[0].Id}/historial-asistencia.csv",
            };
            foreach (var ruta in rutas)
            {
                Esperar(await e.PedirAsync("GET", ruta, e.Docente02), HttpStatusCode.NotFound);
                Esperar(await e.PedirAsync("GET", ruta, estudiante), HttpStatusCode.Forbidden);
                Esperar(await e.PedirAsync("GET", ruta, null), HttpStatusCode.Unauthorized);
                Assert.Equal(HttpStatusCode.OK, (await CsvAsync(e.Client, ruta, e.Docente01)).Codigo);
            }

            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/resumen-asistencia", e.Admin), HttpStatusCode.Forbidden);
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/resumen-asistencia", e.Docente01), HttpStatusCode.Forbidden);
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/resumen-asistencia", null), HttpStatusCode.Unauthorized);

            var (_, admin2) = await e.UsuarioAsync(AulaCheck.Domain.Enums.RolUsuario.Administrador);
            Esperar(await e.PedirAsync("GET", rutas[0], admin2), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", "/api/auth/logout", admin2), HttpStatusCode.NoContent);
            Esperar(await e.PedirAsync("GET", rutas[0], admin2), HttpStatusCode.Unauthorized);
            Assert.Equal(HttpStatusCode.Unauthorized, (await CsvAsync(e.Client, rutas[1], admin2)).Codigo);
            Esperar(await e.PedirAsync("POST", "/api/auth/logout", estudiante), HttpStatusCode.NoContent);
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/resumen-asistencia", estudiante), HttpStatusCode.Unauthorized);
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 7. Compatibilidad con los datos demo y de CanvasSimulator (solo lectura)
    // =====================================================================================================

    [Fact]
    public async Task Compatibilidad_DatosDemoYCanvas_ReportesVaciosSinError()
    {
        await using var e = await EscenarioAsync();
        var huella = await CanvasE2E.HuellaAsync();
        var docente01 = await Http.TokenAsync(e.Client, Docente01, DemoDataSeeder.DemoPassword);
        var docente02 = await Http.TokenAsync(e.Client, Docente02, DemoDataSeeder.DemoPassword);
        var estudiante01 = await Http.TokenAsync(e.Client, "estudiante01@demo.aulacheck.test", DemoDataSeeder.DemoPassword);

        var demo = await e.PedirAsync("GET", "/api/asignaturas/1/reportes/asistencia", docente01);
        Esperar(demo, HttpStatusCode.OK);
        Assert.Equal("0|0|0.00|0", $"{demo.Json.GetProperty("totales").GetProperty("sesiones").GetInt32()}|{demo.Json.GetProperty("totales").GetProperty("registros").GetInt32()}|{demo.Json.GetProperty("totales").GetProperty("porcentajeAsistencia").GetRawText()}|{demo.Json.GetProperty("estudiantes").GetArrayLength()}");
        var csv = await CsvAsync(e.Client, "/api/asignaturas/1/reportes/asistencia.csv", docente01);
        Assert.Equal((HttpStatusCode.OK, 1), (csv.Codigo, csv.Texto.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length)); // solo encabezados
        Esperar(await e.PedirAsync("GET", "/api/sesiones/1/asistencia.csv", docente01), HttpStatusCode.UnprocessableEntity, "SESION_NO_PROCESADA"); // demo 1: Finalizada sin procesar

        var is1 = (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.Asignaturas WHERE Codigo = N'DEMO-IS1' AND Seccion = N'DEMO'"))["Id"]!;
        Esperar(await e.PedirAsync("GET", $"/api/asignaturas/{is1}/reportes/asistencia", docente02), HttpStatusCode.OK);
        var importado = (int)(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT TOP 1 Id FROM academico.Estudiantes WHERE NumeroCuenta LIKE N'DEMO-100%' ORDER BY NumeroCuenta"))[0]["Id"]!;
        var hist = await e.PedirAsync("GET", $"/api/estudiantes/{importado}/historial-asistencia", e.Admin);
        Esperar(hist, HttpStatusCode.OK);
        Assert.Equal(0, hist.Json.GetProperty("registros").GetArrayLength());
        Esperar(await e.PedirAsync("GET", $"/api/estudiantes/{importado}/historial-asistencia", docente02), HttpStatusCode.NotFound); // sin filas en sus asignaturas

        var mio = await e.PedirAsync("GET", "/api/estudiantes/me/resumen-asistencia", estudiante01);
        Esperar(mio, HttpStatusCode.OK);
        Assert.NotEqual(0, mio.Json.GetArrayLength());
        Assert.All(mio.Json.EnumerateArray(), x => Assert.Equal(0, x.GetProperty("sesiones").GetInt32()));
        Assert.Equal(huella, await CanvasE2E.HuellaAsync());
        output.WriteLine("me/resumen de estudiante01 (demo): " + mio.Texto);
    }

    private async Task<EscenarioSesiones> EscenarioAsync()
    {
        Assert.NotNull(_fixture);
        Reloj.Real();
        return await EscenarioSesiones.CrearAsync(ctx.Factory);
    }
}
