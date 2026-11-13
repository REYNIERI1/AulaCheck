using System.Net;
using System.Text.Json;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit.Abstractions;
using static AulaCheck.IntegrationTests.E2E.SesionesE2E;
using static AulaCheck.IntegrationTests.E2E.ZoomE2E;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>Tipo de violación 547 que provoca <see cref="Violacion547EnAsistencia"/>.</summary>
public enum Violacion547Tipo
{
    /// <summary>CHECK: estado fuera de <c>CK_Asistencias_Estado</c> / <c>CK_AjustesAsistencia_EstadoNuevo</c>.</summary>
    Check,

    /// <summary>FK: estudiante inexistente en una fila nueva de <c>Asistencias</c>.</summary>
    ClaveForanea,
}

/// <summary>
/// Antes del guardado de la asistencia, altera una fila nueva de <c>Asistencias</c> (procesar o recalcular) o de
/// <c>AjustesAsistencia</c> (ajustar) para que la base la rechace con un error 547 (CHECK o FK).
/// </summary>
public sealed class Violacion547EnAsistencia(Violacion547Tipo tipo) : SaveChangesInterceptor
{
    private int _armado;

    public int Disparos;

    public void Armar() => Interlocked.Exchange(ref _armado, 1);

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        var tracker = eventData.Context!.ChangeTracker;
        var asistencia = tracker.Entries<Asistencia>().FirstOrDefault(x => x.State == EntityState.Added);
        var ajuste = tracker.Entries<AjusteAsistencia>().FirstOrDefault(x => x.State == EntityState.Added);
        if ((asistencia is not null || ajuste is not null) && Interlocked.Exchange(ref _armado, 0) == 1)
        {
            Interlocked.Increment(ref Disparos);
            if (tipo == Violacion547Tipo.ClaveForanea)
            {
                asistencia!.Property(a => a.EstudianteId).CurrentValue = 2_000_000_000;
            }
            else if (asistencia is not null)
            {
                asistencia.Property(a => a.Estado).CurrentValue = (EstadoAsistencia)99;
            }
            else
            {
                ajuste!.Property(a => a.EstadoNuevo).CurrentValue = (EstadoAsistencia)99;
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

/// <summary>
/// Fase 8, end to end contra AulaCheckDB: procesar (margen, sesión corta, estados), vista previa sin escrituras,
/// recálculo, ajustes manuales, auditoría, permisos, concurrencia y compatibilidad. Sesiones [QA] con participaciones
/// creadas por la ingesta de Zoom (SIMULADA) y reloj falso. La sesión demo 1 solo se lee (vista previa).
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class AsistenciaE2ETests(AulaCheckDbE2EFixture fixture, SesionesE2EContexto ctx, ITestOutputHelper output) : IClassFixture<SesionesE2EContexto>
{
    private readonly AulaCheckDbE2EFixture _fixture = fixture;

    private RelojFalso Reloj => ctx.Reloj;

    private async Task<EscenarioSesiones> EscenarioAsync(SesionesE2EFactory? factory = null)
    {
        Assert.NotNull(_fixture);
        Reloj.Real();
        return await EscenarioSesiones.CrearAsync(factory ?? ctx.Factory);
    }

    private static string Ruta(SesionZoomQa s, string sufijo = "") => $"/api/sesiones/{s.SesionId}/asistencia{sufijo}";

    private static string Estados(JsonElement filas) => string.Join(",", filas.EnumerateArray().Select(f => f.GetProperty("estado").GetString()));

    private static string Totales(JsonElement r)
        => $"{r.GetProperty("total").GetInt32()}|{r.GetProperty("presentes").GetInt32()}|{r.GetProperty("tardes").GetInt32()}|{r.GetProperty("ausentes").GetInt32()}|{r.GetProperty("justificados").GetInt32()}";

    /// <summary>
    /// Sesión finalizada de 100 min (reloj = Fin + 5) con 5 matriculados: A [0-100] Presente, B [12-100] Tarde,
    /// C [0-50] Ausente (50 %), D sin conexión Ausente y E [0-100] con la matrícula RETIRADA después (sigue en el universo).
    /// </summary>
    private async Task<SesionZoomQa> SesionTipicaAsync(EscenarioSesiones e, RelojFalso? reloj = null)
    {
        reloj ??= Reloj;
        var s = await PrepararAsync(e, reloj, matriculados: 5, minutos: 100);
        DateTime M(double m) => s.Inicio.AddMinutes(m);
        var est = s.Estudiantes;
        Esperar(await IngerirAsync(e, s.IdReunion,
            In("A", M(0), est[0].Email), Out("A", M(100), est[0].Email),
            In("B", M(12), est[1].Email), Out("B", M(100), est[1].Email),
            In("C", M(0), est[2].Email), Out("C", M(50), est[2].Email),
            In("E", M(0), est[4].Email), Out("E", M(100), est[4].Email)), HttpStatusCode.OK);
        Esperar(await e.PedirAsync("PATCH", $"/api/asignaturas/{s.AsignaturaId}/matriculas/{est[4].Id}", e.Admin, new { estado = "Retirada" }), HttpStatusCode.OK);
        return s;
    }

    // =====================================================================================================
    // 3, 4, 7, 10. Procesar: margen en sus bordes, vista previa sin escrituras, universo, auditoría y resumen
    // =====================================================================================================

    [Fact]
    public async Task Procesar_MargenEnSusBordes_VistaPreviaSinEscrituras_Universo_Auditoria_YRepetir409()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await SesionTipicaAsync(e);
            var fin = s.Fin!.Value;

            // Vista previa dentro del margen: advertencia y NADA escrito.
            var huella = await HuellaAsync();
            var vp = await e.PedirAsync("GET", Ruta(s, "/vista-previa"), e.Docente01);
            Esperar(vp, HttpStatusCode.OK);
            Assert.Equal(["MARGEN_EVENTOS_PENDIENTE"], vp.Json.GetProperty("advertencias").EnumerateArray().Select(x => x.GetString()));
            Assert.Equal("Presente,Tarde,Ausente,Ausente,Presente", Estados(vp.Json.GetProperty("filas")));
            Assert.Equal(huella, await HuellaAsync());

            // Margen: FinReal + 15 min − 1 tick → 422 con disponibleDesdeUtc; exactamente FinReal + 15 → 200.
            Reloj.Fijar(fin.AddMinutes(15).AddTicks(-1));
            var pronto = await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Docente01);
            Esperar(pronto, HttpStatusCode.UnprocessableEntity, "MARGEN_EVENTOS_PENDIENTE");
            Assert.Equal(fin.AddMinutes(15), pronto.Json.GetProperty("disponibleDesdeUtc").Utc());
            Assert.Equal(huella, await HuellaAsync());

            Reloj.Fijar(fin.AddMinutes(15));
            var vp2 = await e.PedirAsync("GET", Ruta(s, "/vista-previa"), e.Docente01);
            Assert.Equal(0, vp2.Json.GetProperty("advertencias").GetArrayLength());
            var r = await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Docente01);
            Esperar(r, HttpStatusCode.OK);
            var filas = r.Json.GetProperty("filas");
            Assert.Equal(vp2.Json.GetProperty("filas").GetRawText(), filas.GetRawText()); // la vista previa anticipa exactamente
            Assert.Equal("Presente,Tarde,Ausente,Ausente,Presente", Estados(filas));
            Assert.Equal(s.Estudiantes.Select(x => x.Id), filas.EnumerateArray().Select(f => f.GetProperty("estudianteId").GetInt32()));
            Assert.Equal(["CUMPLE", "LLEGADA_TARDIA", "PORCENTAJE_INSUFICIENTE", "SIN_CONEXION", "CUMPLE"], filas.EnumerateArray().Select(f => f.GetProperty("explicacion").GetProperty("codigo").GetString()));
            Assert.Equal("Conexión del 50,00 % (mínimo 75,00 %): 50,00 de 100,00 min.", filas[2].GetProperty("explicacion").GetProperty("texto").GetString());
            Assert.Equal((0m, 0m, JsonValueKind.Null), (filas[3].GetProperty("porcentajeConexion").GetDecimal(), filas[3].GetProperty("minutosConectado").GetDecimal(), filas[3].GetProperty("primeraEntradaUtc").ValueKind));

            var resumen = r.Json.GetProperty("resumen");
            Assert.Equal("5|2|1|2|0", Totales(resumen));
            Assert.Equal(("Procesada", 100m, 10, 75m, 60m, 60m), (resumen.GetProperty("estadoSesion").GetString(), resumen.GetProperty("duracionRealMinutos").GetDecimal(), resumen.GetProperty("toleranciaMinutos").GetInt32(), resumen.GetProperty("porcentajeMinimo").GetDecimal(), resumen.GetProperty("porcentajeAsistencia").GetDecimal(), resumen.GetProperty("porcentajeAsistenciaConJustificados").GetDecimal()));
            Assert.Equal("Procesada", (await FilaSesionAsync(s.SesionId))["Estado"]);
            Assert.Equal(5, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asistencias WHERE SesionClaseId = @s", ("@s", s.SesionId)));

            // O8-1 (cerrada): procesar, vista previa, GET asistencia y resumen coinciden TEXTUALMENTE (2 decimales fijos).
            Assert.Equal(filas.GetRawText(), (await e.PedirAsync("GET", Ruta(s), e.Docente01)).Json.GetRawText());
            Assert.Contains("\"minutosConectado\":100.00,\"porcentajeConexion\":100.00", filas.GetRawText(), StringComparison.Ordinal);
            Assert.Contains("\"minutosConectado\":0.00,\"porcentajeConexion\":0.00", filas.GetRawText(), StringComparison.Ordinal);
            Assert.Contains("\"duracionRealMinutos\":100.00", resumen.GetRawText(), StringComparison.Ordinal);
            Assert.Contains("\"porcentajeAsistencia\":60.00,\"porcentajeAsistenciaConJustificados\":60.00", resumen.GetRawText(), StringComparison.Ordinal);
            Assert.Equal(resumen.GetRawText(), (await e.PedirAsync("GET", Ruta(s, "/vista-previa"), e.Admin)).Json.GetProperty("resumen").GetRawText());
            Assert.Equal(resumen.GetRawText(), (await e.PedirAsync("GET", Ruta(s, "/resumen"), e.Admin)).Json.GetRawText());
            Assert.Equal(resumen.GetRawText(), (await e.PedirAsync("GET", Ruta(s, "/resumen"), e.Admin)).Json.GetRawText());

            // Auditoría AsistenciaProcesada sin datos personales.
            var aud = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT UsuarioId, Detalle FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s AND Accion = N'AsistenciaProcesada'", ("@s", s.SesionId)));
            Assert.Equal(e.UsuarioDocente01, aud["UsuarioId"]);
            var detalle = (string)aud["Detalle"]!;
            output.WriteLine("Detalle AsistenciaProcesada: " + detalle);
            Assert.DoesNotContain("@", detalle, StringComparison.Ordinal);
            Assert.DoesNotContain("[QA]", detalle, StringComparison.Ordinal);
            Assert.DoesNotContain("QA-", detalle, StringComparison.Ordinal);

            // Repetir → 409 con estadoActual; la ingesta posterior queda rechazada (ASISTENCIA_PROCESADA).
            Esperar(await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Admin), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Procesada");
            var tarde = await IngerirAsync(e, s.IdReunion, In("D", s.Inicio.AddMinutes(1), s.Estudiantes[3].Email));
            Assert.Equal("ASISTENCIA_PROCESADA:D:1", Anomalias(tarde.Json, s.Inicio));
            Assert.Equal(5, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asistencias WHERE SesionClaseId = @s", ("@s", s.SesionId)));
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task SesionCorta_DocenteAdminSinYConConfirmacion_MargenAntes_YDuracionCero()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var corta = await PrepararAsync(e, Reloj, matriculados: 1, minutos: 4);
            Esperar(await IngerirAsync(e, corta.IdReunion, In("A", corta.Inicio, corta.Estudiantes[0].Email), Out("A", corta.Inicio.AddMinutes(4), corta.Estudiantes[0].Email)), HttpStatusCode.OK);

            // Dentro del margen, el 422 del margen va antes que el de sesión corta.
            Esperar(await e.PedirAsync("POST", Ruta(corta, "/procesar"), e.Docente01), HttpStatusCode.UnprocessableEntity, "MARGEN_EVENTOS_PENDIENTE");
            Reloj.Fijar(corta.Fin!.Value.AddMinutes(15));
            Esperar(await e.PedirAsync("POST", Ruta(corta, "/procesar"), e.Docente01, new { confirmarSesionCorta = true }), HttpStatusCode.UnprocessableEntity, "SESION_CORTA_REQUIERE_ADMINISTRADOR");
            Esperar(await e.PedirAsync("POST", Ruta(corta, "/procesar"), e.Admin), HttpStatusCode.UnprocessableEntity, "SESION_CORTA_REQUIERE_CONFIRMACION");
            Esperar(await e.PedirAsync("POST", Ruta(corta, "/procesar"), e.Admin, new { confirmarSesionCorta = false }), HttpStatusCode.UnprocessableEntity, "SESION_CORTA_REQUIERE_CONFIRMACION");
            Esperar(await e.PedirAsync("POST", Ruta(corta, "/procesar"), e.Admin, "{\"confirmarSesionCorta\":\"si\"}"), HttpStatusCode.BadRequest);
            var r = await e.PedirAsync("POST", Ruta(corta, "/procesar"), e.Admin, new { confirmarSesionCorta = true });
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal(4m, r.Json.GetProperty("resumen").GetProperty("duracionRealMinutos").GetDecimal()); // nunca el horario programado (90)
            Assert.Equal("Presente", Estados(r.Json.GetProperty("filas")));
            Assert.Contains("\"confirmarSesionCorta\":true", (string)(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Detalle FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s AND Accion = N'AsistenciaProcesada'", ("@s", corta.SesionId)))[0]["Detalle"]!, StringComparison.Ordinal);

            // Duración 0 (finalizada en el mismo instante en que se inició): todos Ausente, SESION_SIN_DURACION.
            var cero = await PrepararAsync(e, Reloj, matriculados: 2, minutos: 0);
            Reloj.Fijar(cero.Fin!.Value.AddMinutes(15));
            var r0 = await e.PedirAsync("POST", Ruta(cero, "/procesar"), e.Admin, new { confirmarSesionCorta = true });
            Esperar(r0, HttpStatusCode.OK);
            Assert.Equal("Ausente,Ausente", Estados(r0.Json.GetProperty("filas")));
            Assert.All(r0.Json.GetProperty("filas").EnumerateArray(), f => Assert.Equal("SESION_SIN_DURACION", f.GetProperty("explicacion").GetProperty("codigo").GetString()));
            Assert.Equal((0m, 0m), (r0.Json.GetProperty("resumen").GetProperty("duracionRealMinutos").GetDecimal(), r0.Json.GetProperty("resumen").GetProperty("porcentajeAsistencia").GetDecimal()));
        }
        finally
        {
            Reloj.Real();
        }
    }

    [Fact]
    public async Task OtrosEstados_Y_TotalesConCeroEstudiantes()
    {
        await using var e = await EscenarioAsync();
        try
        {
            // EnCurso: procesar 409; vista previa 422 SESION_NO_FINALIZADA; consultas 422 SESION_NO_PROCESADA.
            var enCurso = await PrepararAsync(e, Reloj, matriculados: 0, finalizar: false);
            Esperar(await e.PedirAsync("POST", Ruta(enCurso, "/procesar"), e.Admin), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "EnCurso");
            Esperar(await e.PedirAsync("GET", Ruta(enCurso, "/vista-previa"), e.Admin), HttpStatusCode.UnprocessableEntity, "SESION_NO_FINALIZADA");
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{enCurso.SesionId}/finalizar", e.Admin), HttpStatusCode.OK); // libera al docente para la siguiente

            // Finalizada sin procesar: consultar, resumen, recalcular y PATCH → 422 SESION_NO_PROCESADA.
            var fin = await PrepararAsync(e, Reloj, matriculados: 0);
            foreach (var (metodo, sufijo, cuerpo) in new (string, string, object?)[] { ("GET", "", null), ("GET", "/resumen", null), ("POST", "/recalcular", null), ("PATCH", "/1", new { estado = "Presente", motivo = "x" }) })
            {
                Esperar(await e.PedirAsync(metodo, Ruta(fin, sufijo), e.Admin, cuerpo), HttpStatusCode.UnprocessableEntity, "SESION_NO_PROCESADA");
            }

            // Programada y Cancelada: 409.
            Reloj.Real();
            var prog = (await e.CrearSesionAsync(fin.AsignaturaId, SemanaAleatoria().AddHours(9))).Id;
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{prog}/asistencia/procesar", e.Admin), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Programada");
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{prog}/cancelar", e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("POST", $"/api/sesiones/{prog}/asistencia/procesar", e.Admin), HttpStatusCode.Conflict, "TRANSICION_NO_PERMITIDA", "Cancelada");
            Esperar(await e.PedirAsync("POST", "/api/sesiones/2147483647/asistencia/procesar", e.Admin), HttpStatusCode.NotFound);

            // 0 estudiantes: totales 0 y porcentajes 0.
            Reloj.Fijar(fin.Fin!.Value.AddMinutes(15));
            var r = await e.PedirAsync("POST", Ruta(fin, "/procesar"), e.Admin);
            Esperar(r, HttpStatusCode.OK);
            Assert.Equal("0|0|0|0|0", Totales(r.Json.GetProperty("resumen")));
            Assert.Equal((0m, 0m), (r.Json.GetProperty("resumen").GetProperty("porcentajeAsistencia").GetDecimal(), r.Json.GetProperty("resumen").GetProperty("porcentajeAsistenciaConJustificados").GetDecimal()));
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 5-6. Ajustes manuales y recálculo
    // =====================================================================================================

    [Fact]
    public async Task Ajustes_LosCuatroEstados_Validacion_SinCambio_Historial_YRecalculoConservaManuales()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await SesionTipicaAsync(e);
            Reloj.Fijar(s.Fin!.Value.AddMinutes(20));
            Esperar(await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Admin), HttpStatusCode.OK);
            var (a, b, c, d) = (s.Estudiantes[0].Id, s.Estudiantes[1].Id, s.Estudiantes[2].Id, s.Estudiantes[3].Id);

            // Validación (400) y orden: 404 fila → 422 sin cambio.
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{d}"), e.Docente01, new { estado = "Justificado" }), HttpStatusCode.BadRequest);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{d}"), e.Docente01, new { estado = "Justificado", motivo = "   " }), HttpStatusCode.BadRequest);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{d}"), e.Docente01, new { estado = "Justificado", motivo = new string('m', 501) }), HttpStatusCode.BadRequest);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{d}"), e.Docente01, new { estado = "justificado", motivo = "x" }), HttpStatusCode.BadRequest);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, "/2147483647"), e.Docente01, new { estado = "Presente", motivo = "x" }), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{d}"), e.Docente01, new { estado = "Ausente", motivo = "x" }), HttpStatusCode.UnprocessableEntity, "ESTADO_SIN_CAMBIO");

            // Los 4 estados.
            var largo = new string('m', 500);
            var jd = await e.PedirAsync("PATCH", Ruta(s, $"/{d}"), e.Docente01, new { estado = "Justificado", motivo = "  Certificado médico (QA motivo secreto)  " });
            Esperar(jd, HttpStatusCode.OK);
            Assert.Equal(("Justificado", true, "AJUSTE_MANUAL"), (jd.Json.GetProperty("estado").GetString(), jd.Json.GetProperty("esAjusteManual").GetBoolean(), jd.Json.GetProperty("explicacion").GetProperty("codigo").GetString()));
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{a}"), e.Admin, new { estado = "Tarde", motivo = largo }), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{b}"), e.Admin, new { estado = "Presente", motivo = "Problema de red" }), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{a}"), e.Admin, new { estado = "Ausente", motivo = "Segundo ajuste" }), HttpStatusCode.OK);
            var hist = await e.PedirAsync("GET", Ruta(s, $"/{a}/ajustes"), e.Docente01);
            Esperar(hist, HttpStatusCode.OK);
            Assert.Equal(["Presente>Tarde", "Tarde>Ausente"], hist.Json.EnumerateArray().Select(x => $"{x.GetProperty("estadoAnterior").GetString()}>{x.GetProperty("estadoNuevo").GetString()}"));
            Assert.Equal(largo, hist.Json[0].GetProperty("motivo").GetString());
            Assert.Equal(["id", "nombreCompleto", "rol"], hist.Json[0].GetProperty("usuario").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal("Certificado médico (QA motivo secreto)", (await e.PedirAsync("GET", Ruta(s, $"/{d}/ajustes"), e.Admin)).Json[0].GetProperty("motivo").GetString());
            Assert.Equal(4, await ContarAsync("SELECT COUNT(*) AS n FROM academico.AjustesAsistencia j JOIN academico.Asistencias x ON x.Id = j.AsistenciaId WHERE x.SesionClaseId = @s", ("@s", s.SesionId)));
            Assert.Equal(0, (await e.PedirAsync("GET", Ruta(s, $"/{c}/ajustes"), e.Admin)).Json.GetArrayLength());
            Esperar(await e.PedirAsync("GET", Ruta(s, "/2147483647/ajustes"), e.Admin), HttpStatusCode.NotFound);

            // Recálculo: C pasa a [0-100] (participación cambiada por SQL), D (manual Justificado) gana una participación,
            // F es un matriculado nuevo y E (retirado) pierde sus participaciones: su fila se conserva sin cambios.
            Assert.Equal(1, await CanvasE2E.EjecutarAsync("UPDATE academico.Participaciones SET SalidaUtc = @f WHERE SesionClaseId = @s AND EstudianteId = @e", ("@f", s.Fin.Value), ("@s", s.SesionId), ("@e", c)));
            Assert.Equal(1, await CanvasE2E.EjecutarAsync("INSERT INTO academico.Participaciones (SesionClaseId, EstudianteId, EntradaUtc, SalidaUtc) SELECT @s, @e, @i, @f WHERE EXISTS (SELECT 1 FROM academico.SesionesClase WHERE Id = @s AND Titulo LIKE N'[[]QA]%')", ("@s", s.SesionId), ("@e", d), ("@i", s.Inicio.AddMinutes(30)), ("@f", s.Fin.Value)));
            Assert.Equal(1, await CanvasE2E.EjecutarAsync("DELETE FROM academico.Participaciones WHERE SesionClaseId = @s AND EstudianteId = @e", ("@s", s.SesionId), ("@e", s.Estudiantes[4].Id)));
            var f = await FichaAsync(e, s.AsignaturaId, $"QA-{Sufijo()}-F");
            var filaE = string.Join("|", Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT * FROM academico.Asistencias WHERE SesionClaseId = @s AND EstudianteId = @e", ("@s", s.SesionId), ("@e", s.Estudiantes[4].Id))).Values);

            var rec = await e.PedirAsync("POST", Ruta(s, "/recalcular"), e.Docente01);
            Esperar(rec, HttpStatusCode.OK);
            output.WriteLine("Recálculo 1: " + rec.Texto);
            Assert.Equal((1, 2, 3), (rec.Json.GetProperty("nuevas").GetInt32(), rec.Json.GetProperty("actualizadas").GetInt32(), rec.Json.GetProperty("manualesConservadas").GetInt32()));
            Assert.Equal([$"{c}:Ausente>Presente"], rec.Json.GetProperty("cambiosDeEstado").EnumerateArray().Select(x => $"{x.GetProperty("estudianteId").GetInt32()}:{x.GetProperty("anterior").GetString()}>{x.GetProperty("nuevo").GetString()}"));
            var lista = (await e.PedirAsync("GET", Ruta(s), e.Admin)).Json.EnumerateArray().ToDictionary(x => x.GetProperty("estudianteId").GetInt32());
            Assert.Equal(("Justificado", true, 70m), (lista[d].GetProperty("estado").GetString(), lista[d].GetProperty("esAjusteManual").GetBoolean(), lista[d].GetProperty("porcentajeConexion").GetDecimal())); // manual: estado conservado, métricas actualizadas
            Assert.Equal(("Ausente", false), (lista[f.Id].GetProperty("estado").GetString(), lista[f.Id].GetProperty("esAjusteManual").GetBoolean()));
            Assert.Equal(filaE, string.Join("|", Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT * FROM academico.Asistencias WHERE SesionClaseId = @s AND EstudianteId = @e", ("@s", s.SesionId), ("@e", s.Estudiantes[4].Id))).Values));
            Assert.Equal("6|3|0|2|1", $"{rec.Json.GetProperty("totales").GetProperty("total").GetInt32()}|{rec.Json.GetProperty("totales").GetProperty("presentes").GetInt32()}|{rec.Json.GetProperty("totales").GetProperty("tardes").GetInt32()}|{rec.Json.GetProperty("totales").GetProperty("ausentes").GetInt32()}|{rec.Json.GetProperty("totales").GetProperty("justificados").GetInt32()}");

            // Idempotente: el segundo recálculo no cambia nada (ni CalculadoEnUtc), y también se audita.
            var antes = await HuellaAsync();
            var rec2 = await e.PedirAsync("POST", Ruta(s, "/recalcular"), e.Docente01);
            Esperar(rec2, HttpStatusCode.OK);
            Assert.Equal((0, 0, 0), (rec2.Json.GetProperty("nuevas").GetInt32(), rec2.Json.GetProperty("actualizadas").GetInt32(), rec2.Json.GetProperty("cambiosDeEstado").GetArrayLength()));
            Assert.Equal(antes.Where(x => x.StartsWith("academico.Asistencias", StringComparison.Ordinal)), (await HuellaAsync()).Where(x => x.StartsWith("academico.Asistencias", StringComparison.Ordinal)));
            Assert.Equal(2, await ContarAuditoriaAsync(s.SesionId, "AsistenciaRecalculada"));
            foreach (var fila in await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Detalle FROM academico.AuditoriaSesiones WHERE SesionClaseId = @s", ("@s", s.SesionId)))
            {
                Assert.DoesNotContain("motivo secreto", (string)fila["Detalle"]!, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("@", (string)fila["Detalle"]!, StringComparison.Ordinal);
            }

            // El resumen cuenta los justificados aparte.
            var resumen = (await e.PedirAsync("GET", Ruta(s, "/resumen"), e.Admin)).Json;
            Assert.Equal(1, resumen.GetProperty("justificados").GetInt32());
            Assert.True(resumen.GetProperty("porcentajeAsistenciaConJustificados").GetDecimal() > resumen.GetProperty("porcentajeAsistencia").GetDecimal());
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 8. Permisos con tokens reales y "mis asistencias"
    // =====================================================================================================

    [Fact]
    public async Task Permisos_DocenteAjeno404_Estudiante403_MisAsistenciasSoloPropiasYProcesadas_SinMotivo()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await PrepararAsync(e, Reloj, matriculados: 1);
            var (_, fichaYo, yo) = await e.EstudianteAsync(s.AsignaturaId);
            var otra = await PrepararAsync(e, Reloj, matriculados: 0, asignaturaId: s.AsignaturaId); // no procesada
            Reloj.Fijar(s.Fin!.Value.AddMinutes(20));
            Esperar(await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Admin), HttpStatusCode.OK);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, $"/{fichaYo}"), e.Admin, new { estado = "Justificado", motivo = "Motivo privado QA" }), HttpStatusCode.OK);
            var huella = await HuellaAsync();

            var rutas = new (string Metodo, string Sufijo, object? Cuerpo)[]
            {
                ("GET", "/vista-previa", null), ("POST", "/procesar", null), ("POST", "/recalcular", null), ("GET", "", null), ("GET", "/resumen", null),
                ("PATCH", $"/{fichaYo}", new { estado = "Presente", motivo = "x" }), ("GET", $"/{fichaYo}/ajustes", null),
            };
            foreach (var (metodo, sufijo, cuerpo) in rutas)
            {
                Esperar(await e.PedirAsync(metodo, Ruta(s, sufijo), e.Docente02, cuerpo), HttpStatusCode.NotFound);
                Esperar(await e.PedirAsync(metodo, Ruta(s, sufijo), yo, cuerpo), HttpStatusCode.Forbidden);
                Esperar(await e.PedirAsync(metodo, Ruta(s, sufijo), null, cuerpo), HttpStatusCode.Unauthorized);
            }

            Assert.Equal(huella, await HuellaAsync());

            // me/asistencias: solo el Estudiante, solo las suyas, solo Procesada, sin el motivo.
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/asistencias", e.Admin), HttpStatusCode.Forbidden);
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/asistencias", e.Docente01), HttpStatusCode.Forbidden);
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/asistencias", null), HttpStatusCode.Unauthorized);
            var mias = await e.PedirAsync("GET", $"/api/estudiantes/me/asistencias?asignaturaId={s.AsignaturaId}", yo);
            Esperar(mias, HttpStatusCode.OK);
            var item = Assert.Single(mias.Json.GetProperty("items").EnumerateArray());
            Assert.Equal((s.SesionId, "Justificado", true), (item.GetProperty("sesionId").GetInt32(), item.GetProperty("estado").GetString(), item.GetProperty("esAjusteManual").GetBoolean()));
            Assert.Equal(["asignatura", "esAjusteManual", "estado", "explicacion", "inicioRealUtc", "minutosConectado", "porcentajeConexion", "sesionId", "titulo"], item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.DoesNotContain("Motivo privado", mias.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain(otra.SesionId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",", mias.Texto, StringComparison.Ordinal);
            Assert.Equal(0, (await e.PedirAsync("GET", "/api/estudiantes/me/asistencias?asignaturaId=2147483647", yo)).Json.GetProperty("total").GetInt32());
            Esperar(await e.PedirAsync("GET", "/api/estudiantes/me/asistencias?asignaturaId=0", yo), HttpStatusCode.BadRequest);

            // Otro estudiante no ve la de este (no tiene fila en la sesión).
            var (_, _, otroEstudiante) = await e.EstudianteAsync(await e.AsignaturaAsync(e.DocenteId01));
            Assert.Equal(0, (await e.PedirAsync("GET", "/api/estudiantes/me/asistencias", otroEstudiante)).Json.GetProperty("total").GetInt32());

            // Docente dueño: lectura y vista previa de la sesión demo 1 (solo lectura, sin persistir).
            var demo = await Http.TokenAsync(e.Client, Docente01, DemoDataSeeder.DemoPassword);
            var huellaDemo = await HuellaAsync();
            var vp = await e.PedirAsync("GET", "/api/sesiones/1/asistencia/vista-previa", demo);
            Esperar(vp, HttpStatusCode.OK);
            output.WriteLine("Vista previa de la sesión demo 1: " + Totales(vp.Json.GetProperty("resumen")));
            Assert.Equal(huellaDemo, await HuellaAsync());
            Assert.Equal(0, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asistencias WHERE SesionClaseId = 1"));
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // 9. Concurrencia
    // =====================================================================================================

    [Fact]
    public async Task Concurrencia_NProcesar_AjusteContraRecalculo_YProcesarContraIngesta()
    {
        await using var e = await EscenarioAsync();
        try
        {
            var s = await SesionTipicaAsync(e);
            Reloj.Fijar(s.Fin!.Value.AddMinutes(20));
            var rs = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => e.PedirAsync("POST", Ruta(s, "/procesar"), i % 2 == 0 ? e.Admin : e.Docente01)));
            output.WriteLine("procesar × 8: " + string.Join(", ", rs.GroupBy(r => $"{(int)r.Codigo} {r.CodigoError}").Select(g => $"{g.Count()}×{g.Key}")));
            Assert.Single(rs, r => r.Codigo == HttpStatusCode.OK);
            Assert.All(rs.Where(r => r.Codigo != HttpStatusCode.OK), r => Assert.True(r.Codigo == HttpStatusCode.Conflict && r.CodigoError is "TRANSICION_NO_PERMITIDA" or "OPERACION_CONCURRENTE", r.ToString()));
            Assert.Equal(5, await ContarAsync("SELECT COUNT(*) AS n FROM academico.Asistencias WHERE SesionClaseId = @s", ("@s", s.SesionId)));
            Assert.Equal(1, await ContarAuditoriaAsync(s.SesionId, "AsistenciaProcesada"));

            // Ajuste contra recálculo: el manual se conserva siempre.
            var d = s.Estudiantes[3].Id;
            var par = await Task.WhenAll(
                e.PedirAsync("PATCH", Ruta(s, $"/{d}"), e.Docente01, new { estado = "Justificado", motivo = "Concurrente" }),
                e.PedirAsync("POST", Ruta(s, "/recalcular"), e.Admin));
            var (ra, rr) = (par[0], par[1]);
            Esperar(ra, HttpStatusCode.OK);
            Esperar(rr, HttpStatusCode.OK);
            Assert.Equal("Justificado", (string)(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Estado FROM academico.Asistencias WHERE SesionClaseId = @s AND EstudianteId = @e", ("@s", s.SesionId), ("@e", d)))[0]["Estado"]!);
            Assert.Equal(0, (await e.PedirAsync("POST", Ruta(s, "/recalcular"), e.Admin)).Json.GetProperty("actualizadas").GetInt32());

            // Procesar contra ingesta (otra sesión): consistente y el recálculo posterior no cambia nada.
            for (var ronda = 0; ronda < 3; ronda++)
            {
                var t = await PrepararAsync(e, Reloj, matriculados: 1, minutos: 60);
                Reloj.Fijar(t.Fin!.Value.AddMinutes(15));
                var ingesta = IngerirAsync(e, t.IdReunion, In("A", t.Inicio.AddMinutes(1), t.Estudiantes[0].Email), Out("A", t.Fin.Value, t.Estudiantes[0].Email));
                var procesar = e.PedirAsync("POST", Ruta(t, "/procesar"), e.Admin);
                var (ri, rp) = (await ingesta, await procesar);
                output.WriteLine($"ronda {ronda}: ingesta {(int)ri.Codigo} (aceptados {ri.Json.GetProperty("aceptados").GetInt32()}), procesar {(int)rp.Codigo}");
                Esperar(ri, HttpStatusCode.OK);
                Esperar(rp, HttpStatusCode.OK);
                var estado = Estados(rp.Json.GetProperty("filas"));
                Assert.Equal(ri.Json.GetProperty("aceptados").GetInt32() == 2 ? "Presente" : "Ausente", estado);
                Assert.Equal(0, (await e.PedirAsync("POST", Ruta(t, "/recalcular"), e.Admin)).Json.GetProperty("actualizadas").GetInt32());
            }
        }
        finally
        {
            Reloj.Real();
        }
    }

    // =====================================================================================================
    // Error 547 en el guardado (posible defecto informado por backend-dev)
    // =====================================================================================================

    /// <summary>
    /// D8-1 (CORREGIDO): un 547 por CHECK al guardar (procesar, recalcular o ajustar) → 500 sin detalles, log Warning
    /// 8005 solo con <c>SesionId</c> y rollback total; un 547 por FK → 409 <c>CONFLICTO_CONCURRENTE</c>. El 404 queda
    /// solo para la sesión o la fila inexistentes.
    /// </summary>
    [Fact]
    public async Task D8_1_Corregido_Check547Es500ConLog8005_Fk547Es409_EnProcesarRecalcularYAjustar()
    {
        var check = new Violacion547EnAsistencia(Violacion547Tipo.Check);
        var fk = new Violacion547EnAsistencia(Violacion547Tipo.ClaveForanea);
        var reloj = new RelojFalso();
        await using var factory = new SesionesE2EFactory(reloj, [check, fk]);
        await using var e = await EscenarioAsync(factory);
        try
        {
            var s = await PrepararAsync(e, reloj, matriculados: 2);
            reloj.Fijar(s.Fin!.Value.AddMinutes(20));
            var huella = await HuellaAsync();

            async Task Es500(Respuesta r)
            {
                Esperar(r, HttpStatusCode.InternalServerError);
                Assert.DoesNotContain("CK_", r.Texto, StringComparison.Ordinal);
                Assert.DoesNotContain("547", System.Text.RegularExpressions.Regex.Replace(r.Texto, "\"traceId\":\"[^\"]*\"", string.Empty), StringComparison.Ordinal);
                Assert.Equal(huella, await HuellaAsync());
                await Task.CompletedTask;
            }

            // Procesar: CHECK → 500; FK → 409 CONFLICTO_CONCURRENTE. Nada queda a medias (sigue Finalizada).
            check.Armar();
            await Es500(await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Admin));
            fk.Armar();
            var rf = await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Admin);
            Esperar(rf, HttpStatusCode.Conflict, "CONFLICTO_CONCURRENTE");
            Assert.Equal(huella, await HuellaAsync());
            Assert.Equal("Finalizada", (await FilaSesionAsync(s.SesionId))["Estado"]);

            // Sin el fallo, procede.
            Esperar(await e.PedirAsync("POST", Ruta(s, "/procesar"), e.Admin), HttpStatusCode.OK);

            // Recalcular con una matrícula nueva (fila nueva): CHECK → 500; FK → 409.
            await FichaAsync(e, s.AsignaturaId, $"QA-{Sufijo()}-N");
            huella = await HuellaAsync();
            check.Armar();
            await Es500(await e.PedirAsync("POST", Ruta(s, "/recalcular"), e.Admin));
            fk.Armar();
            Esperar(await e.PedirAsync("POST", Ruta(s, "/recalcular"), e.Admin), HttpStatusCode.Conflict, "CONFLICTO_CONCURRENTE");
            Assert.Equal(huella, await HuellaAsync());

            // Ajustar (fila nueva en AjustesAsistencia): CHECK → 500, sin el ajuste ni el cambio de estado.
            check.Armar();
            await Es500(await e.PedirAsync("PATCH", Ruta(s, $"/{s.Estudiantes[0].Id}"), e.Admin, new { estado = "Justificado", motivo = "QA" }));
            Assert.Equal(5, check.Disparos + fk.Disparos);

            // El 404 queda para lo inexistente.
            Esperar(await e.PedirAsync("POST", "/api/sesiones/2147483647/asistencia/recalcular", e.Admin), HttpStatusCode.NotFound);
            Esperar(await e.PedirAsync("PATCH", Ruta(s, "/2147483647"), e.Admin, new { estado = "Justificado", motivo = "QA" }), HttpStatusCode.NotFound);

            // Log Warning 8005 con solo el Id de la sesión.
            var logs = factory.Logs.Entradas.Where(l => l.EventoId == 8005).ToList();
            Assert.Equal(3, logs.Count);
            Assert.All(logs, l =>
            {
                Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, l.Nivel);
                Assert.Contains($"SesionId={s.SesionId}", l.Mensaje, StringComparison.Ordinal);
                Assert.DoesNotContain("@", l.TextoCompleto, StringComparison.Ordinal);
                Assert.DoesNotContain("QA-", l.TextoCompleto, StringComparison.Ordinal);
            });
        }
        finally
        {
            reloj.Real();
        }
    }

    // =====================================================================================================
    // 11. Compatibilidad: DEMO-IS1 con estudiantes de CanvasSimulator y participaciones de Zoom
    // =====================================================================================================

    [Fact]
    public async Task Compatibilidad_DemoIs1_ConEstudiantesImportados_YParticipacionesDeZoom()
    {
        var lineaCanvas = await CanvasE2E.TomarLineaBaseAsync();
        try
        {
            await using var e = await EscenarioAsync();
            try
            {
                var is1 = (int)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM academico.Asignaturas WHERE Codigo = N'DEMO-IS1' AND Seccion = N'DEMO'"))["Id"]!;
                var activos = await ContarAsync("SELECT COUNT(*) AS n FROM academico.Matriculas m JOIN academico.Estudiantes x ON x.Id = m.EstudianteId WHERE m.AsignaturaId = @a AND m.Estado = N'Activa'", ("@a", is1));
                var t = SemanaAleatoria().AddHours(14);
                var s = (await e.CrearSesionAsync(is1, t, 90, e.Docente02)).Id;
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/reunion", e.Docente02), HttpStatusCode.Created);
                Reloj.Fijar(t);
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/iniciar", e.Docente02), HttpStatusCode.OK);
                Reloj.Fijar(t.AddMinutes(90));
                Esperar(await e.PedirAsync("POST", $"/api/sesiones/{s}/finalizar", e.Docente02), HttpStatusCode.OK);
                Reloj.Fijar(t.AddMinutes(95));
                Esperar(await SimularEscenarioAsync(e, s, "llegada-tarde", token: e.Docente02), HttpStatusCode.OK);
                Reloj.Fijar(t.AddMinutes(110));
                var r = await e.PedirAsync("POST", $"/api/sesiones/{s}/asistencia/procesar", e.Docente02);
                Esperar(r, HttpStatusCode.OK);
                var filas = r.Json.GetProperty("filas").EnumerateArray().ToList();
                Assert.Equal(activos, filas.Count);
                Assert.Contains(filas, f => f.GetProperty("numeroCuenta").GetString()!.StartsWith("DEMO-100", StringComparison.Ordinal));
                // llegada-tarde: llegadas 0, 1, 20, 35, 60 → tolerancia 10 y 75 %: Presente, Presente, Tarde, Ausente (61 %), Ausente (33 %).
                Assert.Equal($"{activos}|2|1|{activos - 3}|0", Totales(r.Json.GetProperty("resumen")));
                Assert.DoesNotContain("@", r.Texto, StringComparison.Ordinal);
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
}
