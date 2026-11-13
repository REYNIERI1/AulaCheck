using System.Diagnostics;
using System.Globalization;
using System.Net;
using AulaCheck.Application.Zoom;
using AulaCheck.Domain.Enums;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Entities.Integracion;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit.Abstractions;
using static AulaCheck.IntegrationTests.E2E.SesionesE2E;
using static AulaCheck.IntegrationTests.E2E.ZoomE2E;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Captura lo que una operación de Zoom iba a guardar (entradas del rastreador de cambios) y, si se pide, la aborta
/// lanzando una excepción ANTES de enviar nada a la base: así se observa un reproceso sin persistir.
/// </summary>
public sealed class CapturaYAborto : SaveChangesInterceptor
{
    private int _armado;

    public bool Abortar { get; set; } = true;

    public List<string> Capturado { get; } = [];

    public int Disparos;

    public void Armar() => Interlocked.Exchange(ref _armado, 1);

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        var ctx = eventData.Context!;
        var relevantes = ctx.ChangeTracker.Entries()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && x.Entity is Participacion or EventoParticipante or VinculoParticipante or AuditoriaSesion)
            .ToList();
        if (Volatile.Read(ref _armado) == 1 && relevantes.Count > 0 && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            Interlocked.Increment(ref Disparos);
            foreach (var x in relevantes)
            {
                var cambiadas = x.State == EntityState.Modified
                    ? string.Join(",", x.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name).Order(StringComparer.Ordinal))
                    : string.Empty;
                Capturado.Add($"{x.Entity.GetType().Name}|{x.State}|{cambiadas}");
            }

            if (Abortar)
            {
                throw new InvalidOperationException("Aborto programado por QA (qa-secreto@qa.aulacheck.test).");
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

/// <summary>
/// Fase 7: concurrencia y transacciones de la ingesta contra la AulaCheckDB REAL (bloqueo
/// <c>AulaCheck:Zoom:Sesion:{id}</c>), fallos a mitad de camino, permisos con tokens reales y compatibilidad con
/// CanvasSimulator, la Fase 6 y la sesión demo 1 (sin persistir nada sobre ella).
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class ZoomConcurrenciaE2ETests(AulaCheckDbE2EFixture fixture, SesionesE2EContexto ctx, ITestOutputHelper output) : IClassFixture<SesionesE2EContexto>
{
    private const int N = 8;

    private readonly AulaCheckDbE2EFixture _fixture = fixture;

    private RelojFalso Reloj => ctx.Reloj;

    private async Task<EscenarioSesiones> EscenarioAsync(SesionesE2EFactory? factory = null)
    {
        Assert.NotNull(_fixture);
        Reloj.Real();
        return await EscenarioSesiones.CrearAsync(factory ?? ctx.Factory);
    }

    private static string Resumen(IEnumerable<Respuesta> rs)
        => string.Join(", ", rs.GroupBy(r => $"{(int)r.Codigo} {r.CodigoError}").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Count()}×{g.Key}"));

    private static async Task<(SqlConnection Cn, SqlTransaction Tx)> RetenerAsync(string recurso)
    {
        var cn = new SqlConnection(AulaCheckDbE2EFixture.CadenaConexion);
        await cn.OpenAsync();
        Assert.Equal("AulaCheckDB", cn.Database);
        var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await using var cmd = new SqlCommand("DECLARE @r int; EXEC @r = sp_getapplock @Resource = @rec, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; SELECT @r;", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@rec", System.Data.SqlDbType.NVarChar, 255) { Value = recurso });
        Assert.True(Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) >= 0);
        return (cn, tx);
    }

    private static async Task SoltarAsync((SqlConnection Cn, SqlTransaction Tx) b)
    {
        await b.Tx.RollbackAsync();
        await b.Tx.DisposeAsync();
        await b.Cn.DisposeAsync();
    }

    // =====================================================================================================
    // 14. Concurrencia
    // =====================================================================================================

    [Fact]
    public async Task NIngestasSimultaneasDelMismoLote_SinDuplicados()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 3);
            DateTime M(double m) => s.Inicio.AddMinutes(m);
            var lote = Lote(s.IdReunion,
                In("A", M(0), s.Estudiantes[0].Email), Out("A", M(50), s.Estudiantes[0].Email), In("A", M(55), s.Estudiantes[0].Email),
                In("B", M(1), s.Estudiantes[1].Email), In("C", M(2), s.Estudiantes[2].Email), Out("C", M(80), s.Estudiantes[2].Email));

            var rs = await Task.WhenAll(Enumerable.Range(0, N).Select(_ => e.PedirAsync("POST", "/api/integraciones/zoom/eventos", e.Admin, lote)));
            output.WriteLine("ingesta × " + N + ": " + Resumen(rs) + " | nuevos: " + string.Join(",", rs.Where(r => r.Codigo == HttpStatusCode.OK).Select(r => r.Json.GetProperty("nuevos").GetInt32())));

            Assert.All(rs, r => Assert.True(r.Codigo is HttpStatusCode.OK || (r.Codigo == HttpStatusCode.Conflict && r.CodigoError == "OPERACION_CONCURRENTE"), r.ToString()));
            Assert.Equal(6, rs.Where(r => r.Codigo == HttpStatusCode.OK).Sum(r => r.Json.GetProperty("nuevos").GetInt32()));
            Assert.Equal(6, await ContarAsync("SELECT COUNT(*) AS n FROM integracion.EventosParticipante WHERE ReunionVirtualId = @r", ("@r", s.ReunionId)));
            Assert.Equal("[0-50] [55-90] | [1-90] | [2-80]", (await ParticipacionesAsync(e, s)).Texto);
            Assert.Equal(4, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Participaciones WHERE SesionClaseId = @s", ("@s", s.SesionId)));
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task IngestaContraFinalizarSimultaneos_ConsistenteYSinInterbloqueos()
    {
        await using var e = await EscenarioAsync();
        try
        {
            for (var ronda = 0; ronda < 4; ronda++)
            {
                var s = await PrepararAsync(e, Reloj, matriculados: 2, finalizar: false);
                Reloj.Fijar(s.Inicio.AddMinutes(40));
                Esperar(await IngerirAsync(e, s.IdReunion, In("A", s.Inicio.AddMinutes(1), s.Estudiantes[0].Email)), HttpStatusCode.OK);

                var ingesta = IngerirAsync(e, s.IdReunion, In("B", s.Inicio.AddMinutes(30), s.Estudiantes[1].Email), Out("A", s.Inicio.AddMinutes(35), s.Estudiantes[0].Email));
                var finalizar = e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/finalizar", e.Docente01);
                var (ri, rf) = (await ingesta, await finalizar);
                output.WriteLine($"ronda {ronda}: ingesta {(int)ri.Codigo} {ri.CodigoError}, finalizar {(int)rf.Codigo} {rf.CodigoError}");

                Esperar(rf, HttpStatusCode.OK);
                Esperar(ri, HttpStatusCode.OK); // la ingesta espera o va antes; con la sesión finalizada dentro del margen se acepta igual
                Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Participaciones WHERE SesionClaseId = @s AND SalidaUtc IS NULL", ("@s", s.SesionId)));
                Assert.Equal("[1-35] | [30-40]", (await ParticipacionesAsync(e, s)).Texto);
                Assert.Equal("0|0|0|2", ZoomE2E.Resumen((await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Admin)).Json));
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task VinculacionContraIngesta_Consistente()
    {
        await using var e = await EscenarioAsync();
        try
        {
            for (var ronda = 0; ronda < 4; ronda++)
            {
                var s = await PrepararAsync(e, Reloj, matriculados: 1);
                Esperar(await IngerirAsync(e, s.IdReunion, In("SIN", s.Inicio.AddMinutes(2))), HttpStatusCode.OK);
                var vincular = e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participantes-no-identificados/SIN/vincular", e.Docente01, new { estudianteId = s.Estudiantes[0].Id });
                var ingesta = IngerirAsync(e, s.IdReunion, Out("SIN", s.Inicio.AddMinutes(60)), In("SIN", s.Inicio.AddMinutes(70)));
                var (rv, ri) = (await vincular, await ingesta);
                output.WriteLine($"ronda {ronda}: vincular {(int)rv.Codigo}, ingesta {(int)ri.Codigo}");
                Esperar(rv, HttpStatusCode.OK);
                Esperar(ri, HttpStatusCode.OK);
                Assert.Equal("[2-60] [70-90]", (await ParticipacionesAsync(e, s)).Texto);
                Assert.Equal(3, await ContarAsync("SELECT COUNT(*) AS n FROM integracion.EventosParticipante WHERE ReunionVirtualId = @r AND EstudianteId = @e", ("@r", s.ReunionId), ("@e", s.Estudiantes[0].Id)));
                Assert.Equal("0|0|0|2", ZoomE2E.Resumen((await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", e.Admin)).Json));
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task BloqueoDeLaSesionRetenido_409OperacionConcurrente_EnIngestaReprocesoYFinalizar()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 1, finalizar: false);
            Reloj.Fijar(s.Inicio.AddMinutes(30));
            var huella = await HuellaSesionAsync(s.SesionId);
            var bloqueo = await RetenerAsync(CodigosZoom.RecursoBloqueo(s.SesionId));
            try
            {
                var sw = Stopwatch.StartNew();
                var r = await IngerirAsync(e, s.IdReunion, In("A", s.Inicio.AddMinutes(1), s.Estudiantes[0].Email));
                var espera = sw.Elapsed;
                Esperar(r, HttpStatusCode.Conflict, "OPERACION_CONCURRENTE");
                Assert.InRange(espera, TimeSpan.FromSeconds(9.5), TimeSpan.FromSeconds(25));
                sw.Restart();
                var f = await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/finalizar", e.Docente01);
                Esperar(f, HttpStatusCode.Conflict, "OPERACION_CONCURRENTE");
                output.WriteLine($"Esperas con el bloqueo de la sesión retenido: ingesta {espera.TotalSeconds:F1} s, finalizar {sw.Elapsed.TotalSeconds:F1} s.");
                Assert.Equal("EnCurso", (await FilaSesionAsync(s.SesionId))["Estado"]);
                Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));
            }
            finally
            {
                await SoltarAsync(bloqueo);
            }

            Esperar(await IngerirAsync(e, s.IdReunion, In("A", s.Inicio.AddMinutes(1), s.Estudiantes[0].Email)), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/finalizar", e.Docente01), HttpStatusCode.OK);
            Assert.Equal("[1-30]", (await ParticipacionesAsync(e, s)).Texto);
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task FalloForzadoAMitadDeCamino_NadaQuedaAMedias_EnIngestaVinculacionYReproceso()
    {
        var captura = new CapturaYAborto();
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj, [captura]);
        await using var e = await EscenarioAsync(factory);
        try
        {
            var s = await PrepararAsync(e, reloj, matriculados: 2);
            Esperar(await IngerirAsync(e, s.IdReunion, In("A", s.Inicio.AddMinutes(1), s.Estudiantes[0].Email), In("SIN", s.Inicio.AddMinutes(5))), HttpStatusCode.OK);
            var huella = await HuellaSesionAsync(s.SesionId);

            // Ingesta: eventos nuevos + participaciones en el mismo guardado; falla → nada.
            captura.Armar();
            var r = await IngerirAsync(e, s.IdReunion, Out("A", s.Inicio.AddMinutes(40), s.Estudiantes[0].Email), In("B", s.Inicio.AddMinutes(2), s.Estudiantes[1].Email));
            Esperar(r, HttpStatusCode.InternalServerError);
            Assert.DoesNotContain("qa-secreto", r.Texto, StringComparison.Ordinal);
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));

            // Vinculación: vínculo + eventos + participaciones + auditoría; falla → nada.
            captura.Armar();
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participantes-no-identificados/SIN/vincular", e.Admin, new { estudianteId = s.Estudiantes[1].Id }), HttpStatusCode.InternalServerError);
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));

            // Escenario del simulador: falla → nada.
            captura.Armar();
            Esperar(await SimularEscenarioAsync(e, s.SesionId, "asistencia-normal"), HttpStatusCode.InternalServerError);
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));
            Assert.Equal(3, captura.Disparos);

            // Sin el fallo, todo procede.
            captura.Abortar = false;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participantes-no-identificados/SIN/vincular", e.Admin, new { estudianteId = s.Estudiantes[1].Id }), HttpStatusCode.OK);
            Assert.Equal("[1-90] | [5-90]", (await ParticipacionesAsync(e, s)).Texto);
        }
        finally
        {
            reloj.Real();
        }
    }

    // =====================================================================================================
    // 12. Permisos con tokens reales: docente ajeno 404, Estudiante 403, token revocado 401
    // =====================================================================================================

    [Fact]
    public async Task Permisos_DocenteAjeno404_Estudiante403_TokenRevocado401()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 1);
            var (_, _, estudiante) = await e.EstudianteAsync(s.AsignaturaId);
            var rutas = new (string Metodo, string Ruta, object? Cuerpo)[]
            {
                ("POST", $"/api/sesiones/{s.SesionId}/reunion", null),
                ("GET", $"/api/sesiones/{s.SesionId}/reunion", null),
                ("POST", $"/api/sesiones/{s.SesionId}/simulador/zoom/escenarios/asistencia-normal", new { modo = "Real" }),
                ("POST", $"/api/sesiones/{s.SesionId}/simulador/zoom/aleatorio", new { semilla = 1, participantes = 2, porcentajeNoIdentificados = 0, reconexionesMaximas = 0 }),
                ("POST", $"/api/sesiones/{s.SesionId}/participaciones/reprocesar", null),
                ("GET", $"/api/sesiones/{s.SesionId}/participaciones", null),
                ("GET", $"/api/sesiones/{s.SesionId}/participantes-no-identificados", null),
                ("POST", $"/api/sesiones/{s.SesionId}/participantes-no-identificados/X/vincular", new { estudianteId = s.Estudiantes[0].Id }),
                ("GET", $"/api/sesiones/{s.SesionId}/linea-tiempo", null),
            };
            var huella = await HuellaSesionAsync(s.SesionId);
            foreach (var (metodo, ruta, cuerpo) in rutas)
            {
                Esperar(await e.PedirAsync(metodo, ruta, e.Docente02, cuerpo), HttpStatusCode.NotFound);
                Esperar(await e.PedirAsync(metodo, ruta, estudiante, cuerpo), HttpStatusCode.Forbidden);
                Esperar(await e.PedirAsync(metodo, ruta, null, cuerpo), HttpStatusCode.Unauthorized);
            }

            Esperar(await e.PedirAsync("GET", "/api/simulador/zoom/escenarios", estudiante), HttpStatusCode.Forbidden);
            Esperar(await e.PedirAsync("GET", "/api/simulador/zoom/escenarios", e.Docente02), HttpStatusCode.OK); // cualquier docente
            Esperar(await e.PedirAsync("POST", "/api/integraciones/zoom/eventos", e.Docente01, Lote(s.IdReunion, In("A", s.Inicio))), HttpStatusCode.Forbidden);
            Esperar(await e.PedirAsync("POST", "/api/integraciones/zoom/eventos", estudiante, Lote(s.IdReunion, In("A", s.Inicio))), HttpStatusCode.Forbidden);
            Assert.Equal(huella, await HuellaSesionAsync(s.SesionId));

            // Token revocado (logout) → 401.
            var (_, admin2) = await e.UsuarioAsync(RolUsuario.Administrador);
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/participaciones", admin2), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", "/api/auth/logout", admin2), HttpStatusCode.NoContent);
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/participaciones", admin2), HttpStatusCode.Unauthorized);
            Esperar(await e.PedirAsync("POST", "/api/integraciones/zoom/eventos", admin2, Lote(s.IdReunion, In("A", s.Inicio))), HttpStatusCode.Unauthorized);
        }
        finally
        {
            Reloj.Real();
        }
    }

    /// <summary>Contrato: los correos de los participantes no se registran (se enmascaran) y nunca los cuerpos completos.</summary>
    [Fact]
    public async Task Logs_DeLaIngesta_SinCorreosNiCuerpos()
    {
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj);
        var correos = new List<string> { "invitado77@invitado.zoom.test", "invitado01@invitado.zoom.test" };
        await using (var e = await EscenarioAsync(factory))
        {
            var s = await PrepararAsync(e, reloj, matriculados: 2);
            correos.AddRange(s.Estudiantes.Select(x => x.Email));
            Esperar(await IngerirAsync(e, s.IdReunion, In("A", s.Inicio.AddMinutes(1), s.Estudiantes[0].Email), In("G", s.Inicio.AddMinutes(2), "invitado77@invitado.zoom.test")), HttpStatusCode.OK);
            Esperar(await SimularEscenarioAsync(e, s.SesionId, "no-identificados"), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s.SesionId}/participantes-no-identificados/G/vincular", e.Admin, new { estudianteId = s.Estudiantes[1].Id }), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s.SesionId}/participantes-no-identificados", e.Admin), HttpStatusCode.OK);
        }

        var entradas = factory.Logs.Entradas.ToList();
        Assert.Contains(entradas, l => l.EventoId == 7002); // ingesta registrada (solo Id y conteos)
        Assert.Contains(entradas, l => l.EventoId == 7003);
        foreach (var l in entradas)
        {
            Assert.All(correos, c => Assert.DoesNotContain(c, l.TextoCompleto, StringComparison.OrdinalIgnoreCase)); // correos completos (enmascarados como "ab***@dominio" sí se admiten)
            Assert.DoesNotContain("\"eventos\"", l.TextoCompleto, StringComparison.Ordinal);
            Assert.DoesNotContain("eyJ", l.TextoCompleto, StringComparison.Ordinal);
        }
    }

    // =====================================================================================================
    // 15. Compatibilidad
    // =====================================================================================================

    [Fact]
    public async Task Compatibilidad_DemoIs1_EstudiantesImportadosSinUsuarioSeIdentificanPorCorreo_YAuditoriaFase6()
    {
        var lineaCanvas = await CanvasE2E.TomarLineaBaseAsync();
        Assert.True(lineaCanvas.Sincronizado, "Se esperaba AulaCheckDB con 2026-III sincronizado (DEMO-IS1 importada).");
        try
        {
            await using var e = await EscenarioAsync();
            try
            {
                var is1 = (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.Asignaturas WHERE Codigo = N'DEMO-IS1' AND Seccion = N'DEMO'"))["Id"]!;
                var importados = await AulaCheckDbE2EFixture.ConsultarAsync(
                    "SELECT e.Id, e.EmailInstitucional FROM academico.Estudiantes e JOIN academico.Matriculas m ON m.EstudianteId = e.Id WHERE m.AsignaturaId = @a AND m.Estado = N'Activa' AND e.Activo = 1 AND e.UsuarioId IS NULL AND e.NumeroCuenta LIKE N'DEMO-100%' ORDER BY e.NumeroCuenta",
                    ("@a", is1));
                Assert.NotEmpty(importados);

                var t = SemanaAleatoria().AddHours(14);
                var sesion = (await e.CrearSesionAsync(is1, t, 90, e.Docente02)).Id;
                var reunion = await e.PedirAsync("POST", $"/api/sesiones/{sesion}/reunion", e.Docente02);
                Esperar(reunion, HttpStatusCode.Created);
                Reloj.Fijar(t);
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sesion}/iniciar", e.Docente02), HttpStatusCode.OK);
                Reloj.Fijar(t.AddMinutes(90));
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{sesion}/finalizar", e.Docente02), HttpStatusCode.OK);
                Reloj.Fijar(t.AddMinutes(95));

                var correo = (string)importados[0]["EmailInstitucional"]!;
                var r = await IngerirAsync(e, reunion.Json.GetProperty("idReunionExterna").GetString()!, In("IMP", t.AddMinutes(2), correo.ToUpperInvariant()), Out("IMP", t.AddMinutes(80), correo));
                Esperar(r, HttpStatusCode.OK);
                Assert.Equal(0, r.Json.GetProperty("noIdentificados").GetInt32());
                var p = await e.PedirAsync("GET", $"/api/sesiones/{sesion}/participaciones", e.Docente02);
                var una = Assert.Single(p.Json.EnumerateArray());
                Assert.Equal((int)importados[0]["Id"]!, una.GetProperty("estudianteId").GetInt32());
                Assert.StartsWith("DEMO-100", una.GetProperty("numeroCuenta").GetString(), StringComparison.Ordinal);
                Assert.DoesNotContain("@", p.Texto, StringComparison.Ordinal);

                // El escenario completo también funciona sobre la asignatura importada (sus 5 matriculados activos).
                Esperar(await SimularEscenarioAsync(e, sesion, "llegada-tarde", token: e.Docente02), HttpStatusCode.OK);

                // La auditoría de la Fase 6 de esta sesión sigue intacta y en orden.
                var aud = await e.PedirAsync("GET", $"/api/sesiones/{sesion}/auditoria", e.Docente02);
                Assert.Equal(["Creada", "Iniciada", "Finalizada"], aud.Json.EnumerateArray().Select(x => x.GetProperty("accion").GetString()));
            }
            finally
            {
                Reloj.Real();
            }
        }
        finally
        {
            await CanvasE2E.LimpiarAsync(lineaCanvas);
            await CanvasE2E.VerificarIntegridadAsync(lineaCanvas);
        }
    }

    /// <summary>
    /// Precisión "Datos demo": un reproceso explícito de la sesión 1 deja las 12 participaciones intactas y solo marca
    /// <c>ProcesadoEnUtc</c> de los 2 eventos del invitado no identificado. Se observa SIN persistir: un interceptor
    /// captura lo que se iba a guardar y aborta (rollback); la huella de la base no cambia.
    /// </summary>
    [Fact]
    public async Task Compatibilidad_ReprocesoDeLaSesionDemo1_SinPersistir_DejaLas12ParticipacionesIdenticas()
    {
        var huella = await CanvasE2E.HuellaAsync();
        var captura = new CapturaYAborto();
        await using var factory = new SesionesE2EFactory(new RelojFalso(), [captura]);
        using var client = factory.CreateClient();
        var docente01 = await Http.TokenAsync(client, Docente01, DemoDataSeeder.DemoPassword);
        var antes = await SesionesE2E.PedirAsync(client, "GET", "/api/sesiones/1/participaciones", docente01);
        Esperar(antes, HttpStatusCode.OK);
        Assert.Equal(12, antes.Json.EnumerateArray().Sum(x => x.GetProperty("intervalos").GetArrayLength()));

        captura.Armar();
        var r = await SesionesE2E.PedirAsync(client, "POST", "/api/sesiones/1/participaciones/reprocesar", docente01);
        Esperar(r, HttpStatusCode.InternalServerError); // abortado a propósito antes de guardar
        output.WriteLine("Reproceso de la sesión demo 1 (capturado, no guardado): " + string.Join("; ", captura.Capturado));

        Assert.Equal(1, captura.Disparos);
        Assert.Equal(["EventoParticipante|Modified|ProcesadoEnUtc", "EventoParticipante|Modified|ProcesadoEnUtc"], captura.Capturado);
        Assert.Equal(huella, await CanvasE2E.HuellaAsync());
        Assert.Equal(antes.Texto, (await SesionesE2E.PedirAsync(client, "GET", "/api/sesiones/1/participaciones", docente01)).Texto);
        Assert.Equal(2, await ContarAsync("SELECT COUNT(*) AS n FROM integracion.EventosParticipante WHERE ReunionVirtualId = 1 AND ProcesadoEnUtc IS NULL"));
    }
}
