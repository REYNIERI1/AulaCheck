using System.Net;
using System.Text.Json;
using AulaCheck.Domain.Enums;
using static AulaCheck.IntegrationTests.E2E.SesionesE2E;
using static AulaCheck.IntegrationTests.E2E.ZoomE2E;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Fase 7, end to end contra AulaCheckDB: escenarios del SIMULADOR de Zoom contra el README, modo Escalado,
/// generador aleatorio, idempotencia y reproceso, intervalos, ventana de eventos, identificación, vinculación manual,
/// reuniones, validaciones y límites. No existe ninguna conexión real con Zoom.
/// REGLAS: sesiones [QA] (semana aleatoria desde 2030) en asignaturas [QA] con fichas [QA]; reloj falso en las
/// sesiones y en la ingesta. La limpieza de cada prueba borra, en el orden de las FK, vínculos → eventos → reuniones →
/// participaciones → auditoría → sesiones → datos académicos [QA] → usuarios temporales, y verifica la huella.
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class ZoomE2ETests(AulaCheckDbE2EFixture fixture, SesionesE2EContexto ctx) : IClassFixture<SesionesE2EContexto>
{
    private readonly AulaCheckDbE2EFixture _fixture = fixture;

    private RelojFalso Reloj => ctx.Reloj;

    private async Task<EscenarioSesiones> EscenarioAsync()
    {
        Assert.NotNull(_fixture);
        Reloj.Real();
        return await EscenarioSesiones.CrearAsync(ctx.Factory);
    }

    private static string[] Claves(JsonElement e) => e.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();

    // =====================================================================================================
    // 1-2. Los 9 escenarios (modo Real) contra el README; repetir no escribe; reprocesar es idempotente
    // =====================================================================================================

    [Theory]
    [InlineData("asistencia-normal", "10|10|0|10|0|0", "AJUSTADO_AL_INICIO:SIM-P-0001:-3", "[0-90] | [0-89] | [0-90] | [1-90] | [2-88]")]
    [InlineData("llegada-tarde", "10|10|0|10|0|0", "", "[0-90] | [1-90] | [20-90] | [35-90] | [60-90]")]
    [InlineData("reconexiones", "19|19|0|19|0|0", "INGRESO_REPETIDO:SIM-P-0002:5", "[0-20] [22-50] [51-90] | [1-30] [40-90] | [0-90] | [0-90] | —")]
    [InlineData("salida-temprana", "8|8|0|8|0|0", "", "[0-90] | [0-30] | [0-60] | [2-45] | —")]
    [InlineData("no-identificados", "10|10|0|10|0|3", "", "[0-90] | [0-90] | — | — | —")]
    [InlineData("eventos-duplicados", "11|6|5|6|0|0", "", "[0-90] | [0-90] | [5-85] | — | —")]
    [InlineData("eventos-desordenados", "8|8|0|8|0|0", "", "[0-40] [45-90] | [0-90] | [10-70] | — | —")]
    [InlineData("salida-sin-entrada", "6|6|0|6|0|0", "SALIDA_SIN_ENTRADA:SIM-P-0003:50,SALIDA_SIN_ENTRADA:SIM-P-0001:60", "— | [0-90] | [0-30] | — | —")]
    [InlineData("conectado-al-finalizar", "5|5|0|5|0|1", "AJUSTADO_AL_FIN:SIM-P-0002:92", "[0-90] | [0-90] | [30-90] | — | —")]
    public async Task Escenario_Real_ComoElReadme_RepetirNoEscribe_YReprocesarEsIdempotente(string nombre, string contadores, string anomalias, string intervalos)
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj);
            var r = await SimularEscenarioAsync(e, s.SesionId, nombre, token: e.Docente01);
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal(["aceptados", "anomalias", "duplicados", "noIdentificados", "nuevos", "participaciones", "participantesOmitidos", "rechazados", "recibidos", "reunionId", "sesionId"], Claves(r.Json));
            Assert.Equal((s.SesionId, s.ReunionId, 0), (r.Json.GetProperty("sesionId").GetInt32(), r.Json.GetProperty("reunionId").GetInt32(), r.Json.GetProperty("participantesOmitidos").GetInt32()));
            Assert.Equal(contadores, Contadores(r.Json));
            Assert.Equal(anomalias, Anomalias(r.Json, s.Inicio));
            var (texto, json) = await ParticipacionesAsync(e, s);
            Assert.Equal(intervalos, texto);
            var totalIntervalos = json.EnumerateArray().Sum(p => p.GetProperty("intervalos").GetArrayLength());
            Assert.Equal($"{totalIntervalos}|0|0|0", Resumen(r.Json));
            Assert.All(json.EnumerateArray(), p => Assert.Equal(p.GetProperty("intervalos").GetArrayLength() - 1, p.GetProperty("reconexiones").GetInt32()));

            // Todo queda guardado (los nuevos), con su resultado y sin correos en la línea de tiempo.
            var linea = await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/linea-tiempo", e.Docente01);
            Esperar(linea, HttpStatusCode.OK);
            Assert.Equal(r.Json.GetProperty("nuevos").GetInt32(), linea.Json.GetArrayLength());
            Assert.DoesNotContain("@", linea.Texto, StringComparison.Ordinal);
            var noIdent = await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/participantes-no-identificados", e.Docente01);
            Assert.Equal(r.Json.GetProperty("noIdentificados").GetInt32(), noIdent.Json.GetArrayLength());

            // Repetir el escenario: todo duplicado, nada escrito, mismos Id.
            var huella = await HuellaSesionAsync(s.SesionId);
            var ids = await IdsParticipacionesAsync(s.SesionId);
            var r2 = await SimularEscenarioAsync(e, s.SesionId, nombre);
            Esperar(r2, HttpStatusCode.OK);
            var recibidos = r.Json.GetProperty("recibidos").GetInt32();
            Assert.Equal($"{recibidos}|0|{recibidos}|0|0|{r.Json.GetProperty("noIdentificados").GetInt32()}", Contadores(r2.Json));
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));

            // Reprocesar dos veces: lo mismo, sin escrituras en las participaciones.
            for (var i = 0; i < 2; i++)
            {
                var rep = await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Docente01);
                Esperar(rep, HttpStatusCode.OK);
                Assert.Equal(0, rep.Json.GetProperty("recibidos").GetInt32());
                Assert.Equal($"0|0|0|{totalIntervalos}", Resumen(rep.Json));
                Assert.Equal(ids, await IdsParticipacionesAsync(s.SesionId));
                Assert.Equal(intervalos, (await ParticipacionesAsync(e, s)).Texto);
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Escenario_ConMenosMatriculados_OmiteParticipantes_Y404AntesQue422()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 2);
            var r = await SimularEscenarioAsync(e, s.SesionId, "asistencia-normal");
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal((4, 3), (r.Json.GetProperty("recibidos").GetInt32(), r.Json.GetProperty("participantesOmitidos").GetInt32()));
            Assert.Equal("[0-90] | [0-89]", (await ParticipacionesAsync(e, s)).Texto);

            // Escenario inexistente → 404 (también en una sesión Programada, antes del 422); modo inválido → 400.
            Reloj.Real();
            var programada = (await e.CrearSesionAsync(s.AsignaturaId, SemanaAleatoria().AddHours(9))).Id;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{programada}/reunion", e.Admin), HttpStatusCode.Created);
            Esperar(await SimularEscenarioAsync(e, programada, "no-existe"), HttpStatusCode.NotFound);
            Esperar(await SimularEscenarioAsync(e, programada, "asistencia-normal"), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");
            Esperar(await SimularEscenarioAsync(e, s.SesionId, "asistencia-normal", "real"), HttpStatusCode.BadRequest);
            Esperar(await SimularEscenarioAsync(e, s.SesionId, "ASISTENCIA-NORMAL"), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/simulador/zoom/escenarios/asistencia-normal", e.Admin), HttpStatusCode.OK); // cuerpo vacío: Escalado
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Escenarios_Listado_ParaAdministradorYDocente()
    {
        await using var e = await EscenarioAsync();
        foreach (var token in new[] { e.Admin, e.Docente01 })
        {
            var r = await e.PedirAsync("GET", "/api/simulador/zoom/escenarios", token);
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal(9, r.Json.GetArrayLength());
            Assert.Equal(["descripcion", "duracionNominalMinutos", "eventos", "nombre", "participantes"], Claves(r.Json[0]));
        }
    }

    // =====================================================================================================
    // 1b. Modo Escalado y generador aleatorio
    // =====================================================================================================

    [Fact]
    public async Task Escalado_DentroDeInicioYFinEfectivo_ConservaLaForma()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, minutos: 30); // clase real de 30 min: escala 1/3
            var r = await SimularEscenarioAsync(e, s.SesionId, "conectado-al-finalizar", "Escalado");
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal("5|5|0|5|0|1", Contadores(r.Json));
            Assert.Equal(string.Empty, Anomalias(r.Json, s.Inicio)); // la salida en 92 se recorta al fin efectivo: sin AJUSTADO_AL_FIN
            Assert.Equal("[0-30] | [0-30] | [10-30] | — | —", (await ParticipacionesAsync(e, s)).Texto);
            var linea = await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/linea-tiempo", e.Admin);
            Assert.All(linea.Json.EnumerateArray(), x => Assert.InRange(x.GetProperty("ocurridoEnUtc").Utc(), s.Inicio, s.Fin!.Value));

            var s2 = await PrepararAsync(e, Reloj, minutos: 30);
            var r2 = await SimularEscenarioAsync(e, s2.SesionId, "asistencia-normal", "Escalado");
            Assert.Equal("AJUSTADO_AL_INICIO:SIM-P-0001:-1", Anomalias(r2.Json, s2.Inicio)); // -3 min / 3
            Assert.Equal("[0-30] | [0-29.67] | [0-30] | [0.33-30] | [0.67-29.33]", (await ParticipacionesAsync(e, s2)).Texto);
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Aleatorio_MismaSemillaMismoResultado_Limites_YParticipantesOmitidos()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var cuerpo = new { semilla = 20301, participantes = 8, porcentajeNoIdentificados = 25, reconexionesMaximas = 3, modo = "Real" };
            var s1 = await PrepararAsync(e, Reloj, matriculados: 5);
            var r1 = await e.PedirAsync("POST", $"/api/sesiones/{s1.SesionId}/simulador/zoom/aleatorio", e.Docente01, cuerpo);
            Esperar(r1, HttpStatusCode.OK);
            var s2 = await PrepararAsync(e, Reloj, matriculados: 5);
            var r2 = await e.PedirAsync("POST", $"/api/sesiones/{s2.SesionId}/simulador/zoom/aleatorio", e.Admin, cuerpo);
            Esperar(r2, HttpStatusCode.OK);

            // Mismo contexto (misma forma, 5 matriculados) → mismos eventos relativos, mismas anomalías y mismos intervalos.
            Assert.Equal(Contadores(r1.Json), Contadores(r2.Json));
            Assert.Equal(Anomalias(r1.Json, s1.Inicio), Anomalias(r2.Json, s2.Inicio));
            async Task<string> Linea(SesionZoomQa s)
                => string.Join(";", (await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/linea-tiempo", e.Admin)).Json.EnumerateArray()
                    .Select(x => $"{x.GetProperty("idParticipanteExterno").GetString()}|{x.GetProperty("tipo").GetString()}|{Minutos(x.GetProperty("ocurridoEnUtc").Utc(), s.Inicio)}|{x.GetProperty("resultado").GetString()}"));
            Assert.Equal(await Linea(s1), await Linea(s2));
            Assert.Equal((await ParticipacionesAsync(e, s1)).Texto, (await ParticipacionesAsync(e, s2)).Texto);
            Assert.Equal(1, r1.Json.GetProperty("participantesOmitidos").GetInt32()); // 2 invitados + 6 conocidos pedidos, solo 5 matriculados

            // La misma semilla otra vez sobre la misma reunión: todo duplicado.
            var r3 = await e.PedirAsync("POST", $"/api/sesiones/{s1.SesionId}/simulador/zoom/aleatorio", e.Docente01, cuerpo);
            Assert.Equal(0, r3.Json.GetProperty("nuevos").GetInt32());
            Assert.Equal(r1.Json.GetProperty("recibidos").GetInt32(), r3.Json.GetProperty("duplicados").GetInt32());

            // Límites (400) y máximo de eventos.
            foreach (var malo in new object[]
            {
                new { semilla = 1, participantes = 0, porcentajeNoIdentificados = 0, reconexionesMaximas = 0 },
                new { semilla = 1, participantes = 61, porcentajeNoIdentificados = 0, reconexionesMaximas = 0 },
                new { semilla = 1, participantes = 5, porcentajeNoIdentificados = 51, reconexionesMaximas = 0 },
                new { semilla = 1, participantes = 5, porcentajeNoIdentificados = -1, reconexionesMaximas = 0 },
                new { semilla = 1, participantes = 5, porcentajeNoIdentificados = 0, reconexionesMaximas = 6 },
                new { participantes = 5, porcentajeNoIdentificados = 0, reconexionesMaximas = 0 },
                (object)new { semilla = 1, participantes = 5, porcentajeNoIdentificados = 0, reconexionesMaximas = 0, modo = "Rapido" },
            })
            {
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s1.SesionId}/simulador/zoom/aleatorio", e.Admin, malo), HttpStatusCode.BadRequest);
            }

            var s3 = await PrepararAsync(e, Reloj, matriculados: 1);
            var grande = await e.PedirAsync("POST", $"/api/sesiones/{s3.SesionId}/simulador/zoom/aleatorio", e.Admin, new { semilla = 99, participantes = 60, porcentajeNoIdentificados = 50, reconexionesMaximas = 5, modo = "Real" });
            Esperar(grande, HttpStatusCode.OK);
            Assert.InRange(grande.Json.GetProperty("recibidos").GetInt32(), 31, 500);
            Assert.Equal(29, grande.Json.GetProperty("participantesOmitidos").GetInt32()); // 30 invitados + 1 de 30 conocidos
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 3-6. Reconexiones, duplicados, desorden, salida sin entrada, intervalos abiertos y cierre al finalizar
    // =====================================================================================================

    [Fact]
    public async Task Ingesta_DuplicadosDentroYEntreLotes_Desordenados_ReconexionesYDispositivos()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 3);
            DateTime M(double m) => s.Inicio.AddMinutes(m);
            var (e1, e2) = (s.Estudiantes[0].Email, s.Estudiantes[1].Email);

            // Desordenado y con un duplicado dentro del lote (mismo segundo, distinto milisegundo) y dos dispositivos.
            var r1 = await IngerirAsync(e, s.IdReunion,
                Out("A", M(40), e1), In("A", M(0), e1), In("A", M(0).AddMilliseconds(400), e1), In("A", M(45), e1), Out("A", M(90), e1),
                In("A-movil", M(38), e1), Out("A-movil", M(46), e1), // une [0-40] y [45-90]
                In("B", M(10), e2), Out("B", M(20), e2), In("B", M(30), e2));
            Esperar(r1, HttpStatusCode.OK);
            Assert.Equal("10|9|1|9|0|0", Contadores(r1.Json));

            // Entre lotes: se repite todo y se agrega la salida que faltaba.
            var r2 = await IngerirAsync(e, s.IdReunion, In("B", M(30), e2), Out("B", M(60), e2), Out("A", M(90), e1));
            Assert.Equal("3|1|2|1|0|0", Contadores(r2.Json));
            Assert.Equal("0|1|0|1", Resumen(r2.Json)); // solo B: su intervalo [30-90] (cerrado en FinReal) pasa a [30-60]
            var (texto, json) = await ParticipacionesAsync(e, s);
            Assert.Equal("[0-90] | [10-20] [30-60] | —", texto);
            Assert.Equal(1, json.EnumerateArray().Single(p => p.GetProperty("estudianteId").GetInt32() == s.Estudiantes[1].Id).GetProperty("reconexiones").GetInt32());
            Assert.Equal(90m + 0m, json.EnumerateArray().Single(p => p.GetProperty("estudianteId").GetInt32() == s.Estudiantes[0].Id).GetProperty("minutosConectadoBruto").GetDecimal());
            Assert.Equal(40m, json.EnumerateArray().Single(p => p.GetProperty("estudianteId").GetInt32() == s.Estudiantes[1].Id).GetProperty("minutosConectadoBruto").GetDecimal());

            // Salida sin entrada (no se inventa intervalo) e ingreso repetido.
            var c = s.Estudiantes[2].Email;
            var r3 = await IngerirAsync(e, s.IdReunion, Out("C", M(5), c), In("C", M(10), c), In("C", M(12), c), Out("C", M(20), c), Out("C", M(25), c));
            Assert.Equal("SALIDA_SIN_ENTRADA:C:5,INGRESO_REPETIDO:C:12,SALIDA_SIN_ENTRADA:C:25", Anomalias(r3.Json, s.Inicio));
            Assert.Equal("[0-90] | [10-20] [30-60] | [10-20]", (await ParticipacionesAsync(e, s)).Texto);
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task EnCurso_IntervalosAbiertos_MinutosHastaAhora_YFinalizarLosCierraEnFinReal()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, finalizar: false);
            Reloj.Fijar(s.Inicio.AddMinutes(40));
            var r = await SimularEscenarioAsync(e, s.SesionId, "conectado-al-finalizar");
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal("EVENTO_FUTURO:SIM-P-0002:92", Anomalias(r.Json, s.Inicio)); // la salida en 92 aún es futura
            Assert.Equal("5|5|0|4|1|1", Contadores(r.Json));
            var (texto, json) = await ParticipacionesAsync(e, s);
            Assert.Equal("[0-null] | [0-null] | [30-null] | — | —", texto);
            Assert.Equal(10m, json.EnumerateArray().Single(p => p.GetProperty("estudianteId").GetInt32() == s.Estudiantes[2].Id).GetProperty("minutosConectadoBruto").GetDecimal());

            // Un ingreso exactamente en el instante en que se finalizará.
            Reloj.Fijar(s.Inicio.AddMinutes(60));
            Esperar(await IngerirAsync(e, s.IdReunion, In("D", s.Inicio.AddMinutes(60), s.Estudiantes[3].Email)), HttpStatusCode.OK);
            Assert.Equal("[0-null] | [0-null] | [30-null] | [60-null] | —", (await ParticipacionesAsync(e, s)).Texto);

            // Finalizar cierra en FinReal las abiertas y elimina las de entrada ≥ FinReal (duración cero).
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/finalizar", e.Docente01), HttpStatusCode.OK);
            Assert.Equal("[0-60] | [0-60] | [30-60] | — | —", (await ParticipacionesAsync(e, s)).Texto);

            // El reproceso posterior no cambia nada (las participaciones ya son función de los eventos).
            var rep = await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Admin);
            Assert.Equal("0|0|0|3", Resumen(rep.Json));
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Finalizar_ConElRelojAtrasado_EliminaLaParticipacionConEntradaPosteriorAlFinReal()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, finalizar: false, matriculados: 2);
            Reloj.Fijar(s.Inicio.AddMinutes(50));
            Esperar(await IngerirAsync(e, s.IdReunion, In("A", s.Inicio.AddMinutes(10), s.Estudiantes[0].Email), In("B", s.Inicio.AddMinutes(50), s.Estudiantes[1].Email)), HttpStatusCode.OK);
            Reloj.Fijar(s.Inicio.AddMinutes(45)); // el reloj del servidor retrocede
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/finalizar", e.Admin), HttpStatusCode.OK);
            Assert.Equal("[10-45] | —", (await ParticipacionesAsync(e, s)).Texto);
            var rep = await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Admin);
            Assert.Equal("0|0|0|1", Resumen(rep.Json));
            Assert.Equal("AJUSTADO_AL_FIN:B:50", Anomalias(rep.Json, s.Inicio)); // el ingreso posterior al fin se ajusta y no produce intervalo
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 11. Ventana: tardíos (margen de 15 min en sus bordes), futuro, fuera de horario y ajustes
    // =====================================================================================================

    [Fact]
    public async Task Ventana_MargenDeTardiosEnSusBordes_EventoTardioAuditable_YParticipacionesIntactas()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 2);
            var fin = s.Fin!.Value;
            var a = s.Estudiantes[0].Email;

            Reloj.Fijar(fin.AddMinutes(15)); // borde: admitido
            var r = await IngerirAsync(e, s.IdReunion, In("A", s.Inicio, a), Out("A", fin, a));
            Assert.Equal("2|2|0|2|0|0", Contadores(r.Json));
            var huella = await HuellaSesionAsync(s.SesionId);

            Reloj.Fijar(fin.AddMinutes(15).AddSeconds(1)); // fuera del margen: rechazo general
            var t = await IngerirAsync(e, s.IdReunion, In("B", s.Inicio.AddMinutes(5), s.Estudiantes[1].Email), Out("A", fin, a), In("X", s.Inicio, null));
            Esperar(t, HttpStatusCode.OK);
            Assert.Equal("3|2|1|0|2|1", Contadores(t.Json));
            Assert.Equal("EVENTO_TARDIO:B:5,EVENTO_TARDIO:X:0", string.Join(",", t.Json.GetProperty("anomalias").EnumerateArray().Select(x => $"{x.GetProperty("codigo").GetString()}:{x.GetProperty("idParticipante").GetString()}:{Minutos(x.GetProperty("ocurridoEnUtc").Utc(), s.Inicio)}").Order(StringComparer.Ordinal)));
            Assert.Equal("0|0|0|0", Resumen(t.Json));
            Assert.Equal("[0-90] | —", (await ParticipacionesAsync(e, s)).Texto);

            // Rechazo auditable: guardados como Rechazado EVENTO_TARDIO, con el estudiante identificado; nada más cambió.
            var eventos = await EventosAsync(s.ReunionId);
            Assert.Contains($"B|Ingreso|Rechazado|EVENTO_TARDIO|{s.Estudiantes[1].Id}", eventos);
            Assert.Contains("X|Ingreso|Rechazado|EVENTO_TARDIO|-", eventos);
            var participaciones = huella.Split(';')[0];
            Assert.Equal(participaciones, (await HuellaSesionAsync(s.SesionId)).Split(';')[0]);

            // Ni el reproceso los incorpora.
            Assert.Equal("0|0|0|1", Resumen((await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Admin)).Json));
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Ventana_EventoFuturo_FueraDeHorarioEnSusBordes_YAjustes()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 4); // ahora = Fin + 5 = Inicio + 95
            DateTime M(double m) => s.Inicio.AddMinutes(m);
            var (a, b, c, d) = (s.Estudiantes[0].Email, s.Estudiantes[1].Email, s.Estudiantes[2].Email, s.Estudiantes[3].Email);

            var r = await IngerirAsync(e, s.IdReunion,
                In("A", M(-60), a), Out("A", M(30), a), // borde de la anticipación: aceptado y ajustado
                In("B", M(-60).AddSeconds(-1), b), // 1 s antes: FUERA_DE_HORARIO
                In("C", M(90), c), Out("C", M(92), c), // ingreso en FinReal: aceptado; salida tras FinReal: AJUSTADO_AL_FIN
                In("D", M(90).AddSeconds(1), d), // ingreso tras FinReal: FUERA_DE_HORARIO
                Out("A", M(95), a), // == ahora: no es futuro (y es salida sin entrada)
                Out("C", M(95).AddSeconds(1), c)); // futuro
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal("8|8|0|5|3|0", Contadores(r.Json));
            Assert.Equal(
                "FUERA_DE_HORARIO:B:-60.02,AJUSTADO_AL_INICIO:A:-60,FUERA_DE_HORARIO:D:90.02,AJUSTADO_AL_FIN:C:92,SALIDA_SIN_ENTRADA:A:95,EVENTO_FUTURO:C:95.02", // orden cronológico
                Anomalias(r.Json, s.Inicio));
            Assert.Equal("[0-30] | — | — | —", (await ParticipacionesAsync(e, s)).Texto); // C: [90-90] duración cero, sin intervalo
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 7-9. Identificación, no identificados y vinculación manual
    // =====================================================================================================

    [Fact]
    public async Task Identificacion_CorreoConMayusculasYEspacios_OtraAsignaturaInactivoYRetirado_NoIdentificados_YVinculacion()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 3);
            DateTime M(double m) => s.Inicio.AddMinutes(m);
            var otra = await e.AsignaturaAsync(e.DocenteId01);
            var ajeno = await FichaAsync(e, otra, "QA-" + Sufijo() + "-X");
            var (uno, dos, tres) = (s.Estudiantes[0], s.Estudiantes[1], s.Estudiantes[2]);
            Esperar(await e.PedirAsync("PATCH", $"/api/estudiantes/{dos.Id}/estado", e.Admin, new { activo = false }), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("PATCH", $"/api/asignaturas/{s.AsignaturaId}/matriculas/{tres.Id}", e.Admin, new { estado = "Retirada" }), HttpStatusCode.OK);

            var r = await IngerirAsync(e, s.IdReunion,
                Ev("ParticipantJoined", "P-1", M(1), "  " + uno.Email.ToUpperInvariant() + " ", "Uno"),
                Ev("ParticipantJoined", "P-AJENO", M(2), ajeno.Email, "Ajeno"),
                Ev("ParticipantJoined", "P-INACTIVO", M(3), dos.Email, "Inactivo"),
                Ev("ParticipantJoined", "P-RETIRADO", M(4), tres.Email, "Retirado"),
                Ev("ParticipantJoined", "P-SIN", M(5), null, "Sin correo"),
                Ev("ParticipantLeft", "P-SIN", M(80), null, "Sin correo"));
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal(4, r.Json.GetProperty("noIdentificados").GetInt32());
            Assert.Equal("[1-90] | — | —", (await ParticipacionesAsync(e, s)).Texto);

            // Listado de no identificados: el correo solo aparece aquí; la línea de tiempo no lo incluye.
            var lista = await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/participantes-no-identificados", e.Docente01);
            Esperar(lista, HttpStatusCode.OK);
            Assert.Equal(["P-AJENO", "P-INACTIVO", "P-RETIRADO", "P-SIN"], lista.Json.EnumerateArray().Select(x => x.GetProperty("idParticipanteExterno").GetString()));
            Assert.Equal(["email", "eventos", "idParticipanteExterno", "nombreMostrado", "primerEventoUtc"], Claves(lista.Json[0]));
            Assert.Equal(ajeno.Email, lista.Json[0].GetProperty("email").GetString());
            Assert.Equal((JsonValueKind.Null, 2), (lista.Json[3].GetProperty("email").ValueKind, lista.Json[3].GetProperty("eventos").GetInt32()));
            var linea = await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/linea-tiempo", e.Docente01);
            Assert.DoesNotContain("@", linea.Texto, StringComparison.Ordinal);
            Assert.Equal(["anomalia", "estudianteId", "id", "idParticipanteExterno", "nombreMostrado", "ocurridoEnUtc", "recibidoEnUtc", "resultado", "tipo"], Claves(linea.Json[0]));

            // Vinculación: 422 con el ajeno, el inactivo y el retirado; 404 participante inexistente; 400 id inválido.
            string Ruta(string p) => $"/api/sesiones/{s.SesionId}/participantes-no-identificados/{p}/vincular";
            foreach (var est in new[] { ajeno.Id, dos.Id, tres.Id, int.MaxValue })
            {
                Esperar(await e.PedirAsync("POST", Ruta("P-SIN"), e.Docente01, new { estudianteId = est }), HttpStatusCode.UnprocessableEntity, "ESTUDIANTE_NO_MATRICULADO");
            }

            Esperar(await e.PedirAsync("POST", Ruta("NO-EXISTE"), e.Docente01, new { estudianteId = uno.Id }), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", Ruta("P-SIN"), e.Docente01, new { estudianteId = 0 }), HttpStatusCode.BadRequest);
            Esperar(await e.PedirAsync("POST", Ruta("P-SIN"), e.Docente01, "{}"), HttpStatusCode.BadRequest);
            Esperar(await e.PedirAsync("POST", Ruta("P-1"), e.Docente01, new { estudianteId = uno.Id }), HttpStatusCode.Conflict, "PARTICIPANTE_YA_IDENTIFICADO");
            Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM integracion.VinculosParticipante WHERE ReunionVirtualId = @r", ("@r", s.ReunionId)));

            // Vincular P-SIN con el matriculado 1 (que ya tiene [1-90] por P-1): se unen, sin duplicados.
            var v = await e.PedirAsync("POST", Ruta("P-SIN"), e.Docente01, new { estudianteId = uno.Id });
            Esperar(v, HttpStatusCode.OK);
            Assert.Equal(3, v.Json.GetProperty("noIdentificados").GetInt32());
            Assert.Equal("[1-90] | — | —", (await ParticipacionesAsync(e, s)).Texto);
            Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Participaciones WHERE SesionClaseId = @s", ("@s", s.SesionId)));
            Assert.Equal(2, await ContarAsync("SELECT COUNT(*) AS n FROM integracion.EventosParticipante WHERE ReunionVirtualId = @r AND IdParticipanteExterno = N'P-SIN' AND EstudianteId = @e", ("@r", s.ReunionId), ("@e", uno.Id)));

            // Auditoría ParticipanteVinculado sin correo ni nombre.
            var aud = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Accion, UsuarioId, Detalle FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s AND Accion = N'ParticipanteVinculado'", ("@s", s.SesionId)));
            Assert.Equal(e.UsuarioDocente01, aud["UsuarioId"]);
            using (var detalle = JsonDocument.Parse((string)aud["Detalle"]!))
            {
                Assert.Equal(["estudianteId", "eventos", "idParticipanteExterno", "reunionId"], Claves(detalle.RootElement));
                Assert.Equal((s.ReunionId, "P-SIN", uno.Id, 2), (detalle.RootElement.GetProperty("reunionId").GetInt32(), detalle.RootElement.GetProperty("idParticipanteExterno").GetString(), detalle.RootElement.GetProperty("estudianteId").GetInt32(), detalle.RootElement.GetProperty("eventos").GetInt32()));
            }

            Assert.DoesNotContain("@", (string)aud["Detalle"]!, StringComparison.Ordinal);
            Assert.DoesNotContain("Sin correo", (string)aud["Detalle"]!, StringComparison.Ordinal);
            var porSesion = await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/auditoria", e.Docente01);
            Assert.Contains(porSesion.Json.EnumerateArray(), x => x.GetProperty("accion").GetString() == "ParticipanteVinculado");
            var global = await e.PedirAsync("GET", $"/api/auditoria/sesiones?sesionId={s.SesionId}&accion=ParticipanteVinculado", e.Admin);
            Assert.Equal(1, global.Json.GetProperty("total").GetInt32());

            // Repetir: 409 y nada nuevo; reprocesar no cambia nada.
            Esperar(await e.PedirAsync("POST", Ruta("P-SIN"), e.Docente01, new { estudianteId = uno.Id }), HttpStatusCode.Conflict, "PARTICIPANTE_YA_IDENTIFICADO");
            Assert.Equal("0|0|0|1", Resumen((await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Admin)).Json));

            // Reactivar al inactivo y reprocesar: P-INACTIVO se identifica por su correo.
            Esperar(await e.PedirAsync("PATCH", $"/api/estudiantes/{dos.Id}/estado", e.Admin, new { activo = true }), HttpStatusCode.OK);
            var rep = await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Admin);
            Assert.Equal("1|0|0|1", Resumen(rep.Json));
            Assert.Equal("[1-90] | [3-90] | —", (await ParticipacionesAsync(e, s)).Texto);
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task Vinculacion_EnCurso_YFinalizadaSinMargen_PeroNoEnProgramadaNiCancelada_YSinReunion404()
    {
        await using var e = await EscenarioAsync();
        try
        {
            // Finalizada fuera del margen de tardíos: la vinculación sí se permite (es una corrección del docente).
            var s = await PrepararAsync(e, Reloj, matriculados: 1);
            Esperar(await IngerirAsync(e, s.IdReunion, In("P-SIN", s.Inicio.AddMinutes(3), null)), HttpStatusCode.OK);
            Reloj.Fijar(s.Fin!.Value.AddDays(2));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participantes-no-identificados/P-SIN/vincular", e.Admin, new { estudianteId = s.Estudiantes[0].Id }), HttpStatusCode.OK);
            Assert.Equal("[3-90]", (await ParticipacionesAsync(e, s)).Texto);

            // Programada (con reunión): 422 antes que el 404 del participante; reproceso también 422.
            Reloj.Real();
            var p = (await e.CrearSesionAsync(s.AsignaturaId, SemanaAleatoria().AddHours(8))).Id;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{p}/reunion", e.Admin), HttpStatusCode.Created);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{p}/participantes-no-identificados/NO-EXISTE/vincular", e.Admin, new { estudianteId = s.Estudiantes[0].Id }), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{p}/participaciones/reprocesar", e.Admin), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");

            // Cancelada: 422.
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{p}/cancelar", e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{p}/participantes-no-identificados/X/vincular", e.Admin, new { estudianteId = s.Estudiantes[0].Id }), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");
            Esperar(await IngerirAsync(e, (await e.PedirAsync("GET", $"/api/sesiones/{p}/reunion", e.Admin)).Json.GetProperty("idReunionExterna").GetString()!, In("X", DateTime.UtcNow.AddMinutes(-1))), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");

            // Sin reunión: no identificados y línea de tiempo → [], reproceso y vinculación → 404.
            var sinReunion = (await e.CrearSesionAsync(s.AsignaturaId, SemanaAleatoria().AddHours(7))).Id;
            Assert.Equal(0, (await e.PedirAsync("GET", $"/api/sesiones/{sinReunion}/participantes-no-identificados", e.Admin)).Json.GetArrayLength());
            Assert.Equal(0, (await e.PedirAsync("GET", $"/api/sesiones/{sinReunion}/linea-tiempo", e.Admin)).Json.GetArrayLength());
            Assert.Equal(0, (await e.PedirAsync("GET", $"/api/sesiones/{sinReunion}/participaciones", e.Admin)).Json.GetArrayLength());
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{sinReunion}/reunion", e.Admin), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sinReunion}/participaciones/reprocesar", e.Admin), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sinReunion}/participantes-no-identificados/X/vincular", e.Admin, new { estudianteId = 1 }), HttpStatusCode.NotFound);
            Esperar(await SimularEscenarioAsync(e, sinReunion, "asistencia-normal"), HttpStatusCode.NotFound);
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 10. Reunión: creación en cada estado, REUNION_EXISTENTE, DTO
    // =====================================================================================================

    [Fact]
    public async Task Reunion_CreacionEnCadaEstado_ReunionExistente_YDto()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var a = await e.AsignaturaAsync(e.DocenteId01);
            var t = SemanaAleatoria().AddHours(14);
            var prog = (await e.CrearSesionAsync(a, t)).Id;
            var r = await e.PedirAsync("POST", $"/api/sesiones/{prog}/reunion", e.Docente01);
            Esperar(r, HttpStatusCode.Created);
            Assert.Equal($"/api/sesiones/{prog}/reunion", r.Location!.AbsolutePath);
            Assert.Equal(["creadaEnUtc", "eventos", "id", "idReunionExterna", "proveedor", "sesionId", "simulada"], Claves(r.Json));
            Assert.Matches($"^SIM-ZOOM-S{prog}-[0-9A-F]{{8}}$", r.Json.GetProperty("idReunionExterna").GetString());
            Assert.Equal(("ZoomSimulator", true, 0), (r.Json.GetProperty("proveedor").GetString(), r.Json.GetProperty("simulada").GetBoolean(), r.Json.GetProperty("eventos").GetInt32()));
            Assert.Equal(r.Texto, (await e.PedirAsync("GET", $"/api/sesiones/{prog}/reunion", e.Docente01)).Texto);

            // Segunda reunión en la misma sesión, o un id externo ya usado por otra sesión → 409 REUNION_EXISTENTE.
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{prog}/reunion", e.Admin, new { idReunionExterna = "QA-OTRA-" + Sufijo() }), HttpStatusCode.Conflict, "REUNION_EXISTENTE");
            var enCurso = (await e.CrearSesionAsync(a, t.AddDays(1))).Id;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{enCurso}/reunion", e.Admin, new { idReunionExterna = r.Json.GetProperty("idReunionExterna").GetString() }), HttpStatusCode.Conflict, "REUNION_EXISTENTE");

            // EnCurso: se admite, con id propio (64 caracteres en el borde).
            Reloj.Fijar(t.AddDays(1));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{enCurso}/iniciar", e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{enCurso}/reunion", e.Admin, new { idReunionExterna = "QA-" + new string('x', 62) }), HttpStatusCode.BadRequest); // 65
            var id64 = "QA-" + Sufijo() + new string('y', 53);
            Assert.Equal(64, id64.Length);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{enCurso}/reunion", e.Admin, new { idReunionExterna = id64 }), HttpStatusCode.Created);

            // Finalizada y Cancelada: 422 SESION_NO_ACTIVA.
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{enCurso}/finalizar", e.Admin), HttpStatusCode.OK);
            Reloj.Real();
            var fin = (await e.CrearSesionAsync(a, t.AddDays(2))).Id;
            Reloj.Fijar(t.AddDays(2));
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{fin}/iniciar", e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{fin}/finalizar", e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{fin}/reunion", e.Admin), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");
            Reloj.Real();
            var can = (await e.CrearSesionAsync(a, t.AddDays(3))).Id;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{can}/cancelar", e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{can}/reunion", e.Admin), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");
            Esperar(await e.PedirAsync("POST", "/api/sesiones/2147483647/reunion", e.Admin), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{can}/reunion", e.Admin, new { idReunionExterna = "con espacio" }), HttpStatusCode.BadRequest); // 400 antes que 422
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 13. Validación y límites de la ingesta genérica; orden 401/403 → 413 → 400 → 404 → 422
    // =====================================================================================================

    [Fact]
    public async Task Ingesta_Validaciones_Limites_YOrdenDeComprobacion()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 1);
            var t = s.Inicio.AddMinutes(1);
            const string Ruta = "/api/integraciones/zoom/eventos";
            async Task Es400(object cuerpo) => Esperar(await e.PedirAsync("POST", Ruta, e.Admin, cuerpo), HttpStatusCode.BadRequest);
            var huella = await HuellaSesionAsync(s.SesionId);

            await Es400(Lote(s.IdReunion, In(new string('p', 65), t)));
            await Es400(Lote(s.IdReunion, In("con espacio", t)));
            await Es400(Lote(s.IdReunion, In("P", t, "no-es-correo")));
            await Es400(Lote(s.IdReunion, In("P", t, "a b@qa.aulacheck.test")));
            await Es400(Lote(s.IdReunion, Ev("participant_joined", "P", t)));
            await Es400(Lote(s.IdReunion, Ev("ParticipantJoined", "P", t, nombre: new string('n', 151))));
            await Es400(Lote(s.IdReunion, Ev("ParticipantJoined", "P", t, nombre: "  ")));
            await Es400(Lote(s.IdReunion));
            await Es400(Lote(new string('r', 65), In("P", t)));
            await Es400($$"""{"proveedor":"ZoomSimulator","idReunionExterna":"{{s.IdReunion}}","eventos":[{"tipo":"ParticipantJoined","idParticipante":"P","nombreMostrado":"x","ocurridoEnUtc":"{{t:yyyy-MM-ddTHH:mm:ss}}"}]}""");
            await Es400(new { proveedor = "ZoomSimulator", idReunionExterna = s.IdReunion });
            await Es400(Lote(s.IdReunion, Enumerable.Range(0, 501).Select(i => In("P" + i, t)).ToArray()));
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));

            // Bordes válidos: 500 eventos, id de 64 y correo de 256.
            var correo = new string('c', 256 - "@qa.aulacheck.test".Length) + "@qa.aulacheck.test";
            var ok = await e.PedirAsync("POST", Ruta, e.Admin, Lote(s.IdReunion, Enumerable.Range(0, 499).Select(i => In("P" + i, t)).Append(In(new string('q', 64), t, correo)).ToArray()));
            Esperar(ok, HttpStatusCode.OK);
            Assert.Equal("500|500|0|500|0|500", Contadores(ok.Json));

            // 404: proveedor o reunión inexistentes (400 antes que 404).
            Esperar(await e.PedirAsync("POST", Ruta, e.Admin, Lote("QA-NO-EXISTE-" + Sufijo(), In("P", t))), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", Ruta, e.Admin, new { proveedor = "ZoomReal", idReunionExterna = s.IdReunion, eventos = new[] { In("P", t) } }), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("POST", Ruta, e.Admin, Lote("QA-NO-EXISTE-" + Sufijo(), In("P", t, "malo"))), HttpStatusCode.BadRequest);

            // 413 con Content-Length (cuerpo de ~300 KB, válido en lo demás), antes que la validación; y 401/403 antes que 413.
            var relleno = new string(' ', 300 * 1024);
            var grande = "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"" + s.IdReunion + "\"," + relleno + "\"eventos\":[]}";
            Esperar(await e.PedirAsync("POST", Ruta, e.Admin, grande), HttpStatusCode.RequestEntityTooLarge);
            Esperar(await e.PedirAsync("POST", Ruta, null, grande), HttpStatusCode.Unauthorized);
            Esperar(await e.PedirAsync("POST", Ruta, e.Docente01, grande), HttpStatusCode.Forbidden);
            var justo = "{\"proveedor\":\"ZoomSimulator\",\"idReunionExterna\":\"" + s.IdReunion + "\",\"eventos\":[]}";
            justo = justo.Insert(1, new string(' ', (256 * 1024) - System.Text.Encoding.UTF8.GetByteCount(justo)));
            Assert.Equal(256 * 1024, System.Text.Encoding.UTF8.GetByteCount(justo));
            Esperar(await e.PedirAsync("POST", Ruta, e.Admin, justo), HttpStatusCode.BadRequest); // 256 KB exactos: pasa el límite y falla por eventos vacíos

            // (El 413 sin Content-Length depende del servidor: ver ZoomPermisosTests y la observación O7-1.)

            // 422 SESION_NO_ACTIVA (Programada) con un lote válido; 415 sin Content-Type.
            Reloj.Real();
            var prog = (await e.CrearSesionAsync(s.AsignaturaId, SemanaAleatoria().AddHours(9))).Id;
            var reunionProg = (await e.PedirAsync("POST", $"/api/sesiones/{prog}/reunion", e.Admin)).Json.GetProperty("idReunionExterna").GetString()!;
            Esperar(await e.PedirAsync("POST", Ruta, e.Admin, Lote(reunionProg, In("P", DateTime.UtcNow))), HttpStatusCode.UnprocessableEntity, "SESION_NO_ACTIVA");
            Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM integracion.EventosParticipante WHERE ReunionVirtualId IN (SELECT Id FROM integracion.ReunionesVirtuales WHERE SesionClaseId = @s)", ("@s", prog)));
            Esperar(await e.PedirAsync("POST", Ruta, e.Admin, JsonSerializer.Serialize(Lote(s.IdReunion, In("P", t))), sinContentType: true), HttpStatusCode.UnsupportedMediaType);
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task LimiteDeEventosPorReunion_5000_422LimiteEventos()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 1);
            var t = s.Inicio.AddMinutes(1);

            // 4999 eventos ya guardados (insertados por SQL en la reunión [QA] de la prueba).
            Assert.Equal(4999, await CanvasE2E.EjecutarAsync(
                """
                WITH n AS (SELECT TOP (4999) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b)
                INSERT INTO integracion.EventosParticipante (ReunionVirtualId, IdParticipanteExterno, NombreMostrado, Email, TipoEvento, OcurridoEnUtc, ClaveIdempotencia, Resultado)
                SELECT @r, CONCAT(N'QA-L-', i), N'[QA] Limite', NULL, N'Ingreso', @t, CONCAT(N'QA-LIMITE:', @r, N':', i), N'Aceptado'
                FROM n
                WHERE EXISTS (SELECT 1 FROM integracion.ReunionesVirtuales WHERE Id = @r AND SesionClaseId = @s)
                """,
                ("@r", s.ReunionId), ("@t", t), ("@s", s.SesionId)));

            var huella = await HuellaSesionAsync(s.SesionId);
            Esperar(await IngerirAsync(e, s.IdReunion, In("X1", t), In("X2", t)), HttpStatusCode.UnprocessableEntity, "LIMITE_EVENTOS");
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));

            // Los duplicados no cuentan: 1 nuevo + 1 duplicado del mismo lote → 5000 exactos.
            var ok = await IngerirAsync(e, s.IdReunion, In("X1", t), In("X1", t.AddMilliseconds(10)));
            Esperar(ok, HttpStatusCode.OK);
            Assert.Equal("2|1|1|1|0|5000", Contadores(ok.Json)); // los 4999 insertados no tienen correo: no identificados
            Esperar(await IngerirAsync(e, s.IdReunion, In("X3", t)), HttpStatusCode.UnprocessableEntity, "LIMITE_EVENTOS");
            Esperar(await IngerirAsync(e, s.IdReunion, In("X1", t)), HttpStatusCode.OK); // solo un duplicado: no supera el límite
        }
        finally
        {
            Reloj.Real();
        }
    }


    /// <summary>
    /// D7-1 (CORREGIDO): los identificadores ya no admiten ':' (separador de la clave de idempotencia), así que la
    /// colisión entre reuniones no se puede provocar por la API: ingesta, reunión y vinculación → 400; un escenario
    /// con ':' → 500 ERROR_SIMULADOR. Si aun así el índice global rechaza una clave (2601, forzado aquí por SQL en otra
    /// reunión [QA]), la respuesta es 409 CONFLICTO_IDEMPOTENCIA (no reintentable), sin guardar nada.
    /// </summary>
    [Fact]
    public async Task D7_1_Corregido_IdsConDosPuntos400_EscenarioConDosPuntos500_Y2601DeLaClaveEs409ConflictoIdempotencia()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var t = SemanaAleatoria().AddHours(14);
            var s1 = await PrepararAsync(e, Reloj, matriculados: 1, inicio: t);
            var s2 = await PrepararAsync(e, Reloj, matriculados: 0, inicio: t, asignaturaId: await e.AsignaturaAsync(e.DocenteId02));
            var huella = await HuellaSesionAsync(s1.SesionId);

            // 1. Ningún identificador con ':' entra.
            Esperar(await IngerirAsync(e, s1.IdReunion, In("X:P", t.AddMinutes(1))), HttpStatusCode.BadRequest);
            Esperar(await e.PedirAsync("POST", "/api/integraciones/zoom/eventos", e.Admin, Lote(s1.IdReunion + ":X", In("P", t.AddMinutes(1)))), HttpStatusCode.BadRequest);
            Reloj.Real();
            var programada = (await e.CrearSesionAsync(s1.AsignaturaId, SemanaAleatoria().AddHours(9))).Id;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{programada}/reunion", e.Admin, new { idReunionExterna = "QA-R:X" }), HttpStatusCode.BadRequest);
            Reloj.Fijar(s1.Fin!.Value.AddMinutes(5));
            Esperar(await IngerirAsync(e, s1.IdReunion, In("SIN", t.AddMinutes(2))), HttpStatusCode.OK);
            huella = await HuellaSesionAsync(s1.SesionId);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s1.SesionId}/participantes-no-identificados/S:IN/vincular", e.Admin, new { estudianteId = s1.Estudiantes[0].Id }), HttpStatusCode.BadRequest);
            Assert.Equal(huella, await HuellaSesionAsync(s1.SesionId));

            // 2. 2601 forzado: la clave que la API va a calcular para s1 ya existe en la reunión de s2 (insertada por SQL).
            var instante = t.AddMinutes(3);
            var clave = $"ZoomSimulator:{s1.IdReunion}:P:Ingreso:{instante:yyyyMMdd'T'HHmmss'Z'}";
            Assert.Equal(1, await CanvasE2E.EjecutarAsync(
                """
                INSERT INTO integracion.EventosParticipante (ReunionVirtualId, IdParticipanteExterno, NombreMostrado, TipoEvento, OcurridoEnUtc, ClaveIdempotencia, Resultado)
                SELECT @r, N'QA-OTRO', N'[QA] Choque', N'Ingreso', @t, @c, N'Aceptado'
                WHERE EXISTS (SELECT 1 FROM integracion.ReunionesVirtuales WHERE Id = @r AND SesionClaseId = @s)
                """,
                ("@r", s2.ReunionId), ("@t", instante), ("@c", clave), ("@s", s2.SesionId)));

            for (var intento = 0; intento < 2; intento++)
            {
                var r = await IngerirAsync(e, s1.IdReunion, In("P", instante, s1.Estudiantes[0].Email), In("OTRO", instante));
                Esperar(r, HttpStatusCode.Conflict, "CONFLICTO_IDEMPOTENCIA");
                Assert.Equal(AulaCheck.Application.Zoom.IngestaZoomService.MensajeConflictoIdempotencia, r.Detalle);
                Assert.DoesNotContain("Reintente", r.Detalle!, StringComparison.Ordinal);
                Assert.Equal(huella, await HuellaSesionAsync(s1.SesionId)); // nada a medias (ni el otro evento del lote)
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task D7_1_Corregido_EscenarioConDosPuntos_500ErrorSimulador_SinGuardarNada()
    {
        var raiz = AulaCheck.Pruebas.Compartido.CarpetaTemporalQa.Crear();
        try
        {
            Directory.CreateDirectory(Path.Combine(raiz, "escenarios"));
            var origen = Path.Combine(AulaCheck.Pruebas.Compartido.CarpetaTemporalQa.RaizRepositorio(), "simulators", "data", "zoom", "escenarios", "asistencia-normal.json");
            await File.WriteAllTextAsync(Path.Combine(raiz, "escenarios", "asistencia-normal.json"), (await File.ReadAllTextAsync(origen)).Replace("\"SIM-P-0005\"", "\"SIM:P-0005\"", StringComparison.Ordinal));
            var reloj = new RelojFalso();
            await using var factory = new SesionesE2EFactory(reloj, extra: new() { ["Integrations:Zoom:RutaDatos"] = raiz });
            await using var e = await EscenarioSesiones.CrearAsync(factory);
            var s = await PrepararAsync(e, reloj, matriculados: 5);
            var huella = await HuellaSesionAsync(s.SesionId);
            var r = await SimularEscenarioAsync(e, s.SesionId, "asistencia-normal");
            Esperar(r, HttpStatusCode.InternalServerError, "ERROR_SIMULADOR");
            Assert.DoesNotContain(raiz, r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));
        }
        finally
        {
            AulaCheck.Pruebas.Compartido.CarpetaTemporalQa.Borrar(raiz);
        }
    }
}
