using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using AulaCheck.Application.Sesiones;
using AulaCheck.Domain.Entities.Academico;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit.Abstractions;
using static AulaCheck.IntegrationTests.E2E.SesionesE2E;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>Mensaje de los fallos programados (no debe aparecer en las respuestas).</summary>
internal static class FallosQa
{
    public const string Mensaje = "Fallo programado por QA (qa-secreto@qa.aulacheck.test QA-0001 Bearer eyJ.QA).";
}

/// <summary>Lanza una excepción en el SaveChanges que guarda la auditoría (las escrituras de la sesión ya se hicieron).</summary>
public sealed class FalloEnGuardadoDeAuditoria : SaveChangesInterceptor
{
    private int _armado;

    public int Disparos;

    public void Armar() => Interlocked.Exchange(ref _armado, 1);

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (Volatile.Read(ref _armado) == 1
            && eventData.Context!.ChangeTracker.Entries<AuditoriaSesion>().Any(e => e.State == EntityState.Added)
            && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            Interlocked.Increment(ref Disparos);
            throw new InvalidOperationException(FallosQa.Mensaje);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

/// <summary>Lanza una excepción justo antes de ejecutar el INSERT de la auditoría (nivel de comando).</summary>
public sealed class FalloEnInsertDeAuditoria : DbCommandInterceptor
{
    private int _armado;

    public int Disparos;

    public void Armar() => Interlocked.Exchange(ref _armado, 1);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Volatile.Read(ref _armado) == 1
            && command.CommandText.Contains("INSERT INTO [academico].[AuditoriaSesiones]", StringComparison.OrdinalIgnoreCase)
            && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            Interlocked.Increment(ref Disparos);
            throw new InvalidOperationException(FallosQa.Mensaje);
        }

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}

/// <summary>Falla el COMMIT (antes de enviarlo) o pierde su acuse (después de confirmarse, con un error transitorio).</summary>
public sealed class FalloEnCommit(bool despuesDeConfirmar) : DbTransactionInterceptor
{
    private int _armado;

    public int Disparos;

    public void Armar() => Interlocked.Exchange(ref _armado, 1);

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (!despuesDeConfirmar && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            Interlocked.Increment(ref Disparos);
            throw new InvalidOperationException(FallosQa.Mensaje);
        }

        return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
    }

    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (despuesDeConfirmar && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            Interlocked.Increment(ref Disparos);

            // Error transitorio para la estrategia de reintentos de EF (SqlServerTransientExceptionDetector): repite el trabajo.
            throw new TimeoutException("Acuse del COMMIT perdido (simulado por QA).");
        }

        return base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
    }
}

/// <summary>
/// Carrera FUERA del bloqueo: justo antes de que la API guarde una sesión nueva (o ejecute el UPDATE de la edición),
/// otra conexión que no usa el bloqueo inserta una sesión "gemela" con la misma asignatura e inicio. El índice único
/// filtrado debe rechazar la de la API (2601).
/// </summary>
public sealed class GemelaFueraDelBloqueo : DbCommandInterceptor, ISaveChangesInterceptor
{
    private int _armado;

    public int Disparos;

    /// <summary>Para la edición: asignatura e inicio de la gemela.</summary>
    public (int AsignaturaId, DateTime Inicio)? Destino { get; set; }

    public void Armar() => Interlocked.Exchange(ref _armado, 1);

    public async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        var nueva = eventData.Context!.ChangeTracker.Entries<SesionClase>().FirstOrDefault(e => e.State == EntityState.Added)?.Entity;
        if (nueva is not null && Destino is null && Volatile.Read(ref _armado) == 1 && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            await InsertarGemelaAsync(nueva.AsignaturaId, nueva.InicioProgramadoUtc);
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Destino is { } d
            && command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
            && command.CommandText.Contains("SesionesClase", StringComparison.OrdinalIgnoreCase)
            && Volatile.Read(ref _armado) == 1
            && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            await InsertarGemelaAsync(d.AsignaturaId, d.Inicio);
        }

        return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    private async Task InsertarGemelaAsync(int asignaturaId, DateTime inicio)
    {
        Interlocked.Increment(ref Disparos);
        var n = await CanvasE2E.EjecutarAsync(
            """
            SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;
            INSERT INTO academico.SesionesClase (AsignaturaId, Titulo, InicioProgramadoUtc, FinProgramadoUtc, Estado, ToleranciaMinutos, PorcentajeMinimo)
            SELECT @a, N'[QA] Gemela', @i, DATEADD(MINUTE, 15, @i), N'Programada', 10, 75
            WHERE EXISTS (SELECT 1 FROM academico.Asignaturas WHERE Id = @a AND Codigo LIKE N'QA-%' AND Seccion = N'QA');
            """,
            ("@a", asignaturaId),
            ("@i", inicio));
        Assert.Equal(1, n);
    }
}

/// <summary>
/// Fase 6, concurrencia, idempotencia y consistencia transaccional contra la AulaCheckDB REAL (bloqueo
/// <c>sp_getapplock</c> por docente, UPDATE condicionales, índice único filtrado y auditoría en la misma transacción).
/// Mismas reglas de datos que <see cref="SesionesClaseE2ETests"/>.
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class SesionesClaseConcurrenciaE2ETests(AulaCheckDbE2EFixture fixture, SesionesE2EContexto ctx, ITestOutputHelper output) : IClassFixture<SesionesE2EContexto>
{
    private const int N = 10;

    private readonly AulaCheckDbE2EFixture _fixture = fixture;

    private RelojFalso Reloj => ctx.Reloj;

    private async Task<EscenarioSesiones> EscenarioAsync(SesionesE2EFactory? factory = null)
    {
        Assert.NotNull(_fixture);
        Reloj.Real();
        return await EscenarioSesiones.CrearAsync(factory ?? ctx.Factory);
    }

    private static string Resumen(IEnumerable<Respuesta> respuestas)
        => string.Join(", ", respuestas.GroupBy(r => $"{(int)r.Codigo} {r.CodigoError}").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Count()}×{g.Key}"));

    private static async Task<(SqlConnection Conexion, SqlTransaction Transaccion)> RetenerBloqueoAsync(int docenteId)
    {
        var cn = new SqlConnection(AulaCheckDbE2EFixture.CadenaConexion);
        await cn.OpenAsync();
        Assert.Equal("AulaCheckDB", cn.Database);
        var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        await using var cmd = new SqlCommand(
            "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @rec, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; SELECT @r;",
            cn,
            tx);
        cmd.Parameters.Add(new SqlParameter("@rec", System.Data.SqlDbType.NVarChar, 255) { Value = SesionesClaseService.RecursoBloqueo(docenteId) });
        var r = Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        Assert.True(r >= 0, $"No se obtuvo el bloqueo de prueba ({r}).");
        return (cn, tx);
    }

    private static async Task SoltarAsync((SqlConnection Conexion, SqlTransaction Transaccion) bloqueo)
    {
        await bloqueo.Transaccion.RollbackAsync();
        await bloqueo.Transaccion.DisposeAsync();
        await bloqueo.Conexion.DisposeAsync();
    }

    // =====================================================================================================
    // 11. Concurrencia
    // =====================================================================================================

    [Fact]
    public async Task NIniciarSimultaneos_ExactamenteUno200_ElResto409_YUnaSolaAuditoriaIniciada()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);
        var s = (await e.CrearSesionAsync(a, t)).Id;
        try
        {
            Reloj.Fijar(t);
            var respuestas = await Task.WhenAll(Enumerable.Range(0, N).Select(_ => e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01)));
            output.WriteLine("iniciar × " + N + ": " + Resumen(respuestas));

            Assert.Single(respuestas, r => r.Codigo == HttpStatusCode.OK);
            Assert.All(respuestas.Where(r => r.Codigo != HttpStatusCode.OK), r => Esperar(r, HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "EnCurso"));
            Assert.Equal(1, await ContarAuditoriaAsync(s, "Iniciada"));
            Assert.Equal("EnCurso", (await FilaSesionAsync(s))["Estado"]);

            // Y N finalizar simultáneos.
            var fin = await Task.WhenAll(Enumerable.Range(0, N).Select(_ => e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Docente01)));
            output.WriteLine("finalizar × " + N + ": " + Resumen(fin));
            Assert.Single(fin, r => r.Codigo == HttpStatusCode.OK);
            Assert.All(fin.Where(r => r.Codigo != HttpStatusCode.OK), r => Esperar(r, HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Finalizada"));
            Assert.Equal(1, await ContarAuditoriaAsync(s, "Finalizada"));

            // Y N cancelar simultáneos de otra sesión.
            var c = (await e.CrearSesionAsync(a, t.AddDays(1))).Id;
            var can = await Task.WhenAll(Enumerable.Range(0, N).Select(i => e.PedirAsync("POST", $"/api/sesiones/{c}/cancelar", i % 2 == 0 ? e.Docente01 : e.Admin)));
            output.WriteLine("cancelar × " + N + ": " + Resumen(can));
            Assert.Single(can, r => r.Codigo == HttpStatusCode.OK);
            Assert.All(can.Where(r => r.Codigo != HttpStatusCode.OK), r => Esperar(r, HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Cancelada"));
            Assert.Equal(1, await ContarAuditoriaAsync(c, "Cancelada"));
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task NCreacionesSolapadasDelMismoDocente_ExactamenteUna201()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var b = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);

        // Todas se solapan entre sí: [t + 5i, t + 5i + 60) con i < 10; mitad en cada asignatura y con ambos tokens.
        var respuestas = await Task.WhenAll(Enumerable.Range(0, N).Select(i =>
            e.PedirAsync("POST", $"/api/asignaturas/{(i % 2 == 0 ? a : b)}/sesiones", i % 3 == 0 ? e.Admin : e.Docente01, Sesion(t.AddMinutes(5 * i), 60))));
        output.WriteLine("crear solapadas × " + N + ": " + Resumen(respuestas));

        Assert.Single(respuestas, r => r.Codigo == HttpStatusCode.Created);
        Assert.All(respuestas.Where(r => r.Codigo != HttpStatusCode.Created), r => Esperar(r, HttpStatusCode.Conflict, "CONFLICTO_HORARIO"));
        Assert.Equal(1, await ContarSesionesAsync(a) + await ContarSesionesAsync(b));
        Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones WHERE Id > @x", ("@x", e.Base.MaxAuditoria)));

        // Mismo inicio y misma asignatura × N: también una sola (y el índice nunca se viola en la base).
        var iguales = await Task.WhenAll(Enumerable.Range(0, N).Select(_ => e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t.AddDays(1), 60))));
        output.WriteLine("crear idénticas × " + N + ": " + Resumen(iguales));
        Assert.Single(iguales, r => r.Codigo == HttpStatusCode.Created);
        Assert.All(iguales.Where(r => r.Codigo != HttpStatusCode.Created), r => Esperar(r, HttpStatusCode.Conflict, "CONFLICTO_HORARIO"));
    }

    [Fact]
    public async Task DosRecurrenciasSimultaneasQueSePisan_UnaGanaEntera_LaOtraNoCreaNada()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var b = await e.AsignaturaAsync(e.DocenteId01);
        var lunes = SemanaAleatoria();
        for (var ronda = 0; ronda < 3; ronda++)
        {
            var d0 = DateOnly.FromDateTime(lunes.AddDays(28 * ronda));
            var r1 = Recurrencia(d0, d0.AddDays(20), ["Lunes", "Miercoles"], "19:00", 100); // 6 sesiones
            var r2 = Recurrencia(d0, d0.AddDays(20), ["Lunes", "Viernes"], "19:30", 60); // 6; se pisan los lunes
            var respuestas = await Task.WhenAll(
                e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, r1),
                e.PedirAsync("POST", $"/api/asignaturas/{b}/sesiones/recurrentes", e.Admin, r2));
            output.WriteLine($"ronda {ronda}: " + Resumen(respuestas));

            var ganadora = Assert.Single(respuestas, r => r.Codigo == HttpStatusCode.Created);
            Esperar(Assert.Single(respuestas, r => r.Codigo != HttpStatusCode.Created), HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
            Assert.Equal(6, ganadora.Json.GetProperty("total").GetInt32());
            var serie = ganadora.Json.GetProperty("serieId").GetGuid();
            Assert.Equal(6, await ContarAsync("SELECT COUNT(*) AS n FROM academico.SesionesClase WHERE SerieId = @s", ("@s", serie)));
            Assert.Equal(6 * (ronda + 1), await ContarSesionesAsync(a) + await ContarSesionesAsync(b));
            Assert.Equal(6 * (ronda + 1), await ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones WHERE Id > @x AND Accion = N'Creada'", ("@x", e.Base.MaxAuditoria)));
        }
    }

    [Fact]
    public async Task IniciarSimultaneoDeDosSesionesDelMismoDocente_SoloUnaQuedaEnCurso()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var b = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        try
        {
            for (var ronda = 0; ronda < 4; ronda++)
            {
                var t = semana.AddDays(ronda).AddHours(14);
                Reloj.Real();
                var s1 = (await e.CrearSesionAsync(a, t, 30)).Id;
                var s2 = (await e.CrearSesionAsync(b, t.AddMinutes(30), 30)).Id;
                Reloj.Fijar(t.AddMinutes(15)); // dentro de la ventana de ambas
                var respuestas = await Task.WhenAll(
                    e.PedirAsync("POST", $"/api/sesiones/{s1}/iniciar", e.Docente01),
                    e.PedirAsync("POST", $"/api/sesiones/{s2}/iniciar", e.Admin));
                output.WriteLine($"ronda {ronda}: " + Resumen(respuestas));

                Assert.Single(respuestas, r => r.Codigo == HttpStatusCode.OK);
                Esperar(Assert.Single(respuestas, r => r.Codigo != HttpStatusCode.OK), HttpStatusCode.Conflict, "DOCENTE_CON_SESION_EN_CURSO");
                var enCurso = await AulaCheckDbE2EFixture.ConsultarAsync(
                    "SELECT s.Id FROM academico.SesionesClase s JOIN academico.Asignaturas x ON x.Id = s.AsignaturaId WHERE s.Estado = N'EnCurso' AND x.DocenteId = @d",
                    ("@d", e.DocenteId01));
                var id = (int)Assert.Single(enCurso)["Id"]!;
                Assert.Equal(1, await ContarAsync("SELECT COUNT(*) AS n FROM academico.AuditoriaSesiones WHERE SesionClaseId IN (@a, @b) AND Accion = N'Iniciada'", ("@a", s1), ("@b", s2)));
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{id}/finalizar", e.Docente01), HttpStatusCode.OK);
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task EditarContraIniciarSimultaneos_ResultadoConsistente()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var semana = SemanaAleatoria();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            for (var ronda = 0; ronda < 6; ronda++)
            {
                var t = semana.AddDays(ronda).AddHours(14);
                Reloj.Real();
                var s = (await e.CrearSesionAsync(a, t, 60, titulo: "[QA] Original")).Id;
                Reloj.Fijar(t.AddMinutes(-30)); // dentro de la ventana y con el inicio aún futuro (la edición es válida)
                var editar = e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(t, 60, "[QA] Editada"));
                var iniciar = e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Admin);
                var (ed, ini) = (await editar, await iniciar);
                vistos.Add($"editar {(int)ed.Codigo} {ed.CodigoError} / iniciar {(int)ini.Codigo}");

                // Iniciar siempre procede (la edición solo cambia el título y no saca la sesión de la ventana).
                Esperar(ini, HttpStatusCode.OK);
                var fila = await FilaSesionAsync(s);
                Assert.Equal("EnCurso", fila["Estado"]);
                var acciones = (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Accion FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s ORDER BY Id", ("@s", s))).Select(x => (string)x["Accion"]!).ToList();
                if (ed.Codigo == HttpStatusCode.OK)
                {
                    // La edición se serializó ANTES del inicio.
                    Assert.Equal("[QA] Editada", fila["Titulo"]);
                    Assert.Equal(["Creada", "Modificada", "Iniciada"], acciones);
                }
                else
                {
                    // El inicio ganó: la edición ve EnCurso y no cambia nada.
                    Esperar(ed, HttpStatusCode.Conflict, "SESION_NO_EDITABLE", "EnCurso");
                    Assert.Equal("[QA] Original", fila["Titulo"]);
                    Assert.Equal(["Creada", "Iniciada"], acciones);
                }

                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Admin), HttpStatusCode.OK);
            }
        }
        finally
        {
            Reloj.Real();
        }

        output.WriteLine("Resultados observados: " + string.Join(" | ", vistos));
    }

    [Fact]
    public async Task BloqueoRetenidoMasDe10s_409OperacionConcurrente_SoloParaEseDocente_YLuegoProcede()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var c = await e.AsignaturaAsync(e.DocenteId02);
        var t = SemanaAleatoria().AddHours(14);
        var s = (await e.CrearSesionAsync(a, t.AddDays(1))).Id;

        var bloqueo = await RetenerBloqueoAsync(e.DocenteId01);
        var reloj = Stopwatch.StartNew();
        Respuesta creada;
        Respuesta iniciada;
        try
        {
            // El bloqueo de docente01 no afecta a docente02.
            var otro = Stopwatch.StartNew();
            Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{c}/sesiones", e.Docente02, Sesion(t)), HttpStatusCode.Created);
            Assert.True(otro.Elapsed < TimeSpan.FromSeconds(5), $"docente02 esperó {otro.Elapsed}");

            var inicio = Stopwatch.StartNew();
            creada = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t));
            var esperaCrear = inicio.Elapsed;
            inicio.Restart();
            iniciada = await e.PedirAsync("POST", $"/api/sesiones/{s}/cancelar", e.Docente01);
            var esperaCancelar = inicio.Elapsed;
            output.WriteLine($"Espera con el bloqueo retenido: crear {esperaCrear.TotalSeconds:F1} s, cancelar {esperaCancelar.TotalSeconds:F1} s; bloqueo retenido {reloj.Elapsed.TotalSeconds:F1} s.");

            Esperar(creada, HttpStatusCode.Conflict, "OPERACION_CONCURRENTE");
            Assert.Equal(SesionesClaseService.MensajeOperacionConcurrente, creada.Detalle); // O6-1: texto nuevo
            Esperar(iniciada, HttpStatusCode.Conflict, "OPERACION_CONCURRENTE");
            Assert.InRange(esperaCrear, TimeSpan.FromSeconds(9.5), TimeSpan.FromSeconds(20));
            Assert.InRange(esperaCancelar, TimeSpan.FromSeconds(9.5), TimeSpan.FromSeconds(20));
            Assert.Equal(1, await ContarSesionesAsync(a));
            Assert.Equal("Programada", (await FilaSesionAsync(s))["Estado"]);
        }
        finally
        {
            await SoltarAsync(bloqueo);
        }

        // Reintentable: al soltarse, ambas proceden.
        Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t)), HttpStatusCode.Created);
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/cancelar", e.Docente01), HttpStatusCode.OK);
    }

    [Fact]
    public async Task CambioDeDocenteDuranteLaEsperaDelBloqueo_409OperacionConcurrente_SinCrearNada()
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);

        var bloqueo = await RetenerBloqueoAsync(e.DocenteId01);
        Task<Respuesta> pendiente;
        try
        {
            pendiente = e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Admin, Sesion(t));
            await Task.Delay(TimeSpan.FromSeconds(2)); // la petición ya espera el bloqueo de docente01
            Assert.False(pendiente.IsCompleted, "La creación no esperó el bloqueo.");
            Assert.Equal(1, await CanvasE2E.EjecutarAsync(
                "UPDATE academico.Asignaturas SET DocenteId = @d WHERE Id = @a AND Codigo LIKE N'QA-%' AND Seccion = N'QA'",
                ("@d", e.DocenteId02),
                ("@a", a)));
        }
        finally
        {
            await SoltarAsync(bloqueo);
        }

        var r = await pendiente;
        Esperar(r, HttpStatusCode.Conflict, "OPERACION_CONCURRENTE");
        Assert.Equal(0, await ContarSesionesAsync(a));

        // Con el docente nuevo, la siguiente ya procede.
        Esperar(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente02, Sesion(t)), HttpStatusCode.Created);
    }

    /// <summary>
    /// Precisión "Cambio de docente durante la espera del bloqueo → 409 OPERACION_CONCURRENTE" en las cuatro operaciones
    /// sobre una sesión existente. Regresión de D6-1 (corregido): cancelar y finalizar comprueban ahora el docente dentro
    /// del bloqueo, igual que editar e iniciar. Siempre 409, sin cambios en la fila ni auditoría nueva.
    /// </summary>
    [Theory]
    [InlineData("editar")]
    [InlineData("iniciar")]
    [InlineData("cancelar")] // D6-1 (corregido): antes respondía 200
    [InlineData("finalizar")] // D6-1 (corregido): antes respondía 200
    public async Task CambioDeDocenteDuranteLaEspera_EnOperacionesSobreUnaSesion(string accion)
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);
        var s = (await e.CrearSesionAsync(a, t, 60, e.Docente01)).Id;
        try
        {
            Reloj.Fijar(t.AddMinutes(-30));
            if (accion == "finalizar")
            {
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.OK);
            }

            var antes = string.Join("|", (await FilaSesionAsync(s)).Values);
            var auditoriaAntes = await ContarAuditoriaAsync(s);
            var r = await ConCambioDeDocenteDuranteLaEsperaAsync(e, a, () => accion == "editar"
                ? e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(t, 60, "[QA] Tras el cambio"))
                : e.PedirAsync("POST", $"/api/sesiones/{s}/{accion}", e.Docente01));
            output.WriteLine($"{accion} con cambio de docente durante la espera: {r}");

            Esperar(r, HttpStatusCode.Conflict, "OPERACION_CONCURRENTE");
            Assert.Equal(SesionesClaseService.MensajeOperacionConcurrente, r.Detalle);
            Assert.Equal(antes, string.Join("|", (await FilaSesionAsync(s)).Values));
            Assert.Equal(auditoriaAntes, await ContarAuditoriaAsync(s));

            // El docente nuevo sí puede operar después; el anterior ya no la ve.
            Esperar(await e.PedirAsync("GET", $"/api/sesiones/{s}", e.Docente01), HttpStatusCode.NotFound);
            if (accion is "cancelar" or "finalizar")
            {
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/{accion}", e.Docente02), HttpStatusCode.OK);
                Assert.Equal(auditoriaAntes + 1, await ContarAuditoriaAsync(s));
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    /// <summary>
    /// Cambio de docente Y de estado durante la espera. Orden dentro del bloqueo (aceptado por el coordinador):
    /// en iniciar el estado se comprueba antes → 409 TRANSICION_NO_PERMITIDA; en cancelar y finalizar el docente se
    /// comprueba antes → 409 OPERACION_CONCURRENTE. En todos los casos, sin cambios y sin auditoría.
    /// </summary>
    [Theory]
    [InlineData("iniciar", "EnCurso", "TRANSICION_NO_PERMITIDA")]
    [InlineData("cancelar", "EnCurso", "OPERACION_CONCURRENTE")]
    [InlineData("finalizar", "Finalizada", "OPERACION_CONCURRENTE")]
    public async Task CambioDeDocenteYDeEstadoDuranteLaEspera_OrdenDeComprobacion(string accion, string estadoForzado, string codigo)
    {
        await using var e = await EscenarioAsync();
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);
        var s = (await e.CrearSesionAsync(a, t, 60, e.Docente01)).Id;
        try
        {
            Reloj.Fijar(t.AddMinutes(-30));
            if (accion == "finalizar")
            {
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.OK);
            }

            var auditoriaAntes = await ContarAuditoriaAsync(s);
            var r = await ConCambioDeDocenteDuranteLaEsperaAsync(
                e,
                a,
                () => e.PedirAsync("POST", $"/api/sesiones/{s}/{accion}", e.Docente01),
                () => ForzarEstadoAsync(e.Base, s, Enum.Parse<AulaCheck.Domain.Enums.EstadoSesion>(estadoForzado), t.AddMinutes(-30), estadoForzado == "Finalizada" ? t.AddMinutes(-20) : null));
            output.WriteLine($"{accion} con cambio de docente y de estado ({estadoForzado}) durante la espera: {r}");

            Esperar(r, HttpStatusCode.Conflict, codigo, codigo == "TRANSICION_NO_PERMITIDA" ? estadoForzado : null);
            Assert.Equal(estadoForzado, (await FilaSesionAsync(s))["Estado"]);
            Assert.Equal(auditoriaAntes, await ContarAuditoriaAsync(s));
        }
        finally
        {
            Reloj.Real();
        }
    }

    /// <summary>
    /// Retiene el bloqueo de docente01, lanza la operación (que espera), reasigna la asignatura [QA] a docente02 y,
    /// opcionalmente, ejecuta otro cambio; después suelta el bloqueo y devuelve la respuesta.
    /// </summary>
    private static async Task<Respuesta> ConCambioDeDocenteDuranteLaEsperaAsync(EscenarioSesiones e, int asignaturaId, Func<Task<Respuesta>> operacion, Func<Task>? otroCambio = null)
    {
        var bloqueo = await RetenerBloqueoAsync(e.DocenteId01);
        Task<Respuesta> pendiente;
        try
        {
            pendiente = operacion();
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.False(pendiente.IsCompleted, "La operación no esperó el bloqueo.");
            Assert.Equal(1, await CanvasE2E.EjecutarAsync(
                "UPDATE academico.Asignaturas SET DocenteId = @d WHERE Id = @a AND Codigo LIKE N'QA-%' AND Seccion = N'QA'",
                ("@d", e.DocenteId02),
                ("@a", asignaturaId)));
            if (otroCambio is not null)
            {
                await otroCambio();
            }
        }
        finally
        {
            await SoltarAsync(bloqueo);
        }

        return await pendiente;
    }

    // =====================================================================================================
    // 10c. Consistencia transaccional: fallos entre el guardado de la sesión y el de la auditoría
    // =====================================================================================================

    private static void Es500SinDetallesInternos(Respuesta r)
    {
        Esperar(r, HttpStatusCode.InternalServerError);
        Assert.DoesNotContain("Fallo programado", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("qa-secreto", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Acuse", r.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FalloEnElGuardadoDeLaAuditoria_NadaQuedaAMedias_EnNingunaOperacion()
    {
        var fallo = new FalloEnGuardadoDeAuditoria();
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj, [fallo]);
        await using var e = await EscenarioAsync(factory);
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);
        var huella = await HuellaAsync();

        // Crear: la sesión ya se insertó en la transacción cuando falla la auditoría → no queda ni la sesión ni la auditoría.
        fallo.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t)));
        Assert.Equal(1, fallo.Disparos);
        Assert.Equal(0, await ContarSesionesAsync(a));
        Assert.Equal(huella, await HuellaAsync());

        // Recurrencia: tampoco queda ninguna de la serie.
        fallo.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, Recurrencia(DateOnly.FromDateTime(t), DateOnly.FromDateTime(t).AddDays(13), ["Lunes", "Miercoles"])));
        Assert.Equal(0, await ContarSesionesAsync(a));
        Assert.Equal(huella, await HuellaAsync());

        // Sin el fallo, la misma operación procede (no quedó nada bloqueado ni a medias).
        var s = (await e.CrearSesionAsync(a, t, 60, e.Docente01, titulo: "[QA] Base")).Id;
        var fila = string.Join("|", (await FilaSesionAsync(s)).Values);

        // Editar: el UPDATE condicional ya se ejecutó cuando falla la auditoría → la fila vuelve a su valor.
        fallo.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(t.AddHours(1), 30, "[QA] No debe quedar")));
        Assert.Equal(fila, string.Join("|", (await FilaSesionAsync(s)).Values));

        // Cancelar.
        fallo.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/sesiones/{s}/cancelar", e.Docente01, new { motivo = "No debe quedar" }));
        Assert.Equal(fila, string.Join("|", (await FilaSesionAsync(s)).Values));

        // Iniciar.
        reloj.Fijar(t);
        fallo.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01));
        Assert.Equal(fila, string.Join("|", (await FilaSesionAsync(s)).Values));
        Assert.Equal(["Creada"], (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Accion FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s", ("@s", s))).Select(x => (string)x["Accion"]!));

        // Finalizar.
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.OK);
        var enCurso = string.Join("|", (await FilaSesionAsync(s)).Values);
        reloj.Fijar(t.AddMinutes(30));
        fallo.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Docente01));
        Assert.Equal(enCurso, string.Join("|", (await FilaSesionAsync(s)).Values));
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Docente01), HttpStatusCode.OK);
        Assert.Equal(["Creada", "Iniciada", "Finalizada"], (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Accion FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s ORDER BY Id", ("@s", s))).Select(x => (string)x["Accion"]!));
        Assert.Equal(6, fallo.Disparos);

        // El mensaje de la excepción no se registró en los logs.
        Assert.DoesNotContain(factory.Logs.Entradas, l => l.Mensaje.Contains("qa-secreto", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FalloEnElComandoInsertDeLaAuditoria_YEnElCommit_NadaQuedaAMedias()
    {
        var insert = new FalloEnInsertDeAuditoria();
        var commit = new FalloEnCommit(despuesDeConfirmar: false);
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj, [insert, commit]);
        await using var e = await EscenarioAsync(factory);
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);

        insert.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t)));
        Assert.Equal(1, insert.Disparos);
        Assert.Equal(0, await ContarSesionesAsync(a));

        commit.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, Recurrencia(DateOnly.FromDateTime(t), DateOnly.FromDateTime(t).AddDays(6), ["Lunes", "Martes"])));
        Assert.Equal(1, commit.Disparos);
        Assert.Equal(0, await ContarSesionesAsync(a));

        var s = (await e.CrearSesionAsync(a, t, 60, e.Docente01)).Id;
        reloj.Fijar(t);
        insert.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01));
        Assert.Equal("Programada", (await FilaSesionAsync(s))["Estado"]);
        Assert.Null((await FilaSesionAsync(s))["InicioRealUtc"]);
        commit.Armar();
        Es500SinDetallesInternos(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01));
        Assert.Equal("Programada", (await FilaSesionAsync(s))["Estado"]);
        Assert.Equal(1, await ContarAuditoriaAsync(s));
        Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01), HttpStatusCode.OK);
    }

    [Fact]
    public async Task PerdidaDelAcuseDelCommit_ElReintentoResponde409_NuncaUnDuplicado()
    {
        var acuse = new FalloEnCommit(despuesDeConfirmar: true);
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj, [acuse]);
        await using var e = await EscenarioAsync(factory);
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);

        // Crear: el COMMIT llegó a la base; la estrategia repite el trabajo, que ve su propia sesión → 409, una sola fila.
        acuse.Armar();
        var r = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t));
        output.WriteLine("crear con acuse perdido: " + r);
        Assert.Equal(1, acuse.Disparos);
        Esperar(r, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.Equal(1, await ContarSesionesAsync(a));
        var s = (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.SesionesClase WHERE AsignaturaId = @a", ("@a", a)))["Id"]!;
        Assert.Equal(1, await ContarAuditoriaAsync(s, "Creada"));

        // Recurrencia: igual, sin duplicar la serie.
        acuse.Armar();
        var d0 = DateOnly.FromDateTime(t.AddDays(7));
        var rr = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones/recurrentes", e.Docente01, Recurrencia(d0, d0.AddDays(6), ["Lunes", "Jueves"]));
        output.WriteLine("recurrencia con acuse perdido: " + rr);
        Esperar(rr, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.Equal(3, await ContarSesionesAsync(a));

        // Iniciar: la transición ya se confirmó; el reintento ve EnCurso → 409 con estadoActual, una sola auditoría.
        reloj.Fijar(t);
        acuse.Armar();
        var ini = await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente01);
        output.WriteLine("iniciar con acuse perdido: " + ini);
        Esperar(ini, HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "EnCurso");
        Assert.Equal(1, await ContarAuditoriaAsync(s, "Iniciada"));
        Assert.Equal("EnCurso", (await FilaSesionAsync(s))["Estado"]);
        Assert.Equal(3, acuse.Disparos);
    }

    // =====================================================================================================
    // 8b. Índice único filtrado (2601) ante una carrera fuera del bloqueo
    // =====================================================================================================

    [Fact]
    public async Task CarreraFueraDelBloqueo_ElIndiceUnicoFiltradoRechaza_409ConflictoHorario_SinNadaAMedias()
    {
        var gemela = new GemelaFueraDelBloqueo();
        await using var factory = new SesionesE2EFactory(new RelojFalso(), [gemela]);
        await using var e = await EscenarioAsync(factory);
        var a = await e.AsignaturaAsync(e.DocenteId01);
        var t = SemanaAleatoria().AddHours(14);

        // Creación: entre la comprobación de conflictos y el INSERT, otra conexión inserta la gemela.
        gemela.Armar();
        var r = await e.PedirAsync("POST", $"/api/asignaturas/{a}/sesiones", e.Docente01, Sesion(t, 60, "[QA] De la API"));
        Assert.Equal(1, gemela.Disparos);
        Esperar(r, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.Equal(SesionesClaseService.MensajeConflictoIndice, r.Detalle);
        var filas = await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id, Titulo FROM academico.SesionesClase WHERE AsignaturaId = @a", ("@a", a));
        var unica = Assert.Single(filas);
        Assert.Equal("[QA] Gemela", unica["Titulo"]);
        Assert.Equal(0, await ContarAuditoriaAsync((int)unica["Id"]!));

        // Edición: entre la comprobación y el UPDATE, la gemela ocupa el inicio de destino.
        var s = (await e.CrearSesionAsync(a, t.AddDays(1), 60, e.Docente01, titulo: "[QA] Editable")).Id;
        var fila = string.Join("|", (await FilaSesionAsync(s)).Values);
        gemela.Destino = (a, t.AddDays(2));
        gemela.Armar();
        var ed = await e.PedirAsync("PUT", $"/api/sesiones/{s}", e.Docente01, Sesion(t.AddDays(2), 60, "[QA] Editable"));
        Assert.Equal(2, gemela.Disparos);
        Esperar(ed, HttpStatusCode.Conflict, "CONFLICTO_HORARIO");
        Assert.Equal(SesionesClaseService.MensajeConflictoIndice, ed.Detalle);
        Assert.Equal(fila, string.Join("|", (await FilaSesionAsync(s)).Values));
        Assert.Equal(["Creada"], (await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Accion FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s", ("@s", s))).Select(x => (string)x["Accion"]!));
    }
}
