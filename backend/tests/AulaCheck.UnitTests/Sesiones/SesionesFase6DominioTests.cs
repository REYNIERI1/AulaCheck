using System.Text.Json;
using AulaCheck.Application.Sesiones;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests.Sesiones;

/// <summary>
/// Fase 6, dominio y piezas puras: <see cref="SesionClase.Reprogramar"/> y <see cref="SesionClase.Cancelar"/>,
/// <see cref="AuditoriaSesion"/>, los parámetros predeterminados de <see cref="Asignatura"/>, el JSON de
/// <see cref="DetalleAuditoriaSesion"/> y la validación de <see cref="SesionesOptions"/>.
/// </summary>
public sealed class SesionesFase6DominioTests
{
    private static readonly DateTime Inicio = new(2030, 2, 4, 14, 0, 0, DateTimeKind.Utc);

    private static SesionClase Nueva(Guid? serie = null) => new(1, "Sesión", Inicio, Inicio.AddMinutes(90), 10, 75m, false, serie);

    private static JsonElement Json(string texto)
    {
        using var doc = JsonDocument.Parse(texto);
        return doc.RootElement.Clone();
    }

    private static string[] Claves(JsonElement e) => e.EnumerateObject().Select(p => p.Name).ToArray();

    // ---------------------------------------------------------------- SesionClase (Fase 6)

    [Fact]
    public void Constructor_GuardaParametrosPersonalizadosYSerie_YRechazaSerieVacia()
    {
        var serie = Guid.NewGuid();
        var s = new SesionClase(1, "  Título  ", Inicio, Inicio.AddMinutes(60), 20, 80.5m, true, serie);

        Assert.Equal("Título", s.Titulo);
        Assert.True(s.ParametrosPersonalizados);
        Assert.Equal(serie, s.SerieId);
        Assert.Equal(EstadoSesion.Programada, s.Estado);
        Assert.False(Nueva().ParametrosPersonalizados);
        Assert.Null(Nueva().SerieId);
        Assert.Throws<ArgumentException>(() => new SesionClase(1, "X", Inicio, Inicio.AddMinutes(60), 10, 75m, false, Guid.Empty));
    }

    [Fact]
    public void Constructor_PorcentajeConTresDecimales_SeRechaza()
    {
        Assert.Throws<ArgumentException>(() => new SesionClase(1, "X", Inicio, Inicio.AddMinutes(60), 10, 75.001m));
        Assert.Equal(75.01m, new SesionClase(1, "X", Inicio, Inicio.AddMinutes(60), 10, 75.01m).PorcentajeMinimo);
    }

    [Fact]
    public void Reprogramar_SinCambios_DevuelveListaVacia()
    {
        var s = Nueva();
        Assert.Empty(s.Reprogramar(" Sesión ", Inicio, Inicio.AddMinutes(90), 10, 75.00m, false));
    }

    [Fact]
    public void Reprogramar_DevuelveSoloLosCamposCambiados_EnOrdenFijo()
    {
        var s = Nueva();

        var cambios = s.Reprogramar("Nueva", Inicio, Inicio.AddMinutes(120), 15, 75m, true);

        Assert.Equal(["titulo", "finProgramadoUtc", "toleranciaMinutos", "parametrosPersonalizados"], cambios.Select(c => c.Campo));
        Assert.Equal(new CambioSesion("titulo", "Sesión", "Nueva"), cambios[0]);
        Assert.Equal(Inicio.AddMinutes(90), cambios[1].Antes);
        Assert.Equal(Inicio.AddMinutes(120), cambios[1].Despues);
        Assert.Equal(10, cambios[2].Antes);
        Assert.Equal(15, cambios[2].Despues);
        Assert.False(Assert.IsType<bool>(cambios[3].Antes));
        Assert.True(Assert.IsType<bool>(cambios[3].Despues));
        Assert.Equal("Nueva", s.Titulo);
        Assert.Equal(15, s.ToleranciaMinutos);
    }

    [Fact]
    public void Reprogramar_ValoresInvalidos_NoCambiaNada()
    {
        var s = Nueva();

        Assert.Throws<ArgumentException>(() => s.Reprogramar("Otro", Inicio, Inicio.AddMinutes(14), 10, 75m, false));
        Assert.Throws<ArgumentException>(() => s.Reprogramar("Otro", Inicio, Inicio.AddMinutes(481), 10, 75m, false));
        Assert.Throws<ArgumentException>(() => s.Reprogramar("Otro", Inicio, Inicio.AddMinutes(60), 61, 75m, false));
        Assert.Throws<ArgumentException>(() => s.Reprogramar("Otro", Inicio, Inicio.AddMinutes(60), 10, 100.01m, false));
        Assert.Throws<ArgumentException>(() => s.Reprogramar(new string('x', 151), Inicio, Inicio.AddMinutes(60), 10, 75m, false));
        Assert.Throws<ArgumentException>(() => s.Reprogramar("   ", Inicio, Inicio.AddMinutes(60), 10, 75m, false));

        Assert.Equal("Sesión", s.Titulo);
        Assert.Equal(Inicio.AddMinutes(90), s.FinProgramadoUtc);
        Assert.Equal(10, s.ToleranciaMinutos);
    }

    [Theory]
    [InlineData(EstadoSesion.EnCurso)]
    [InlineData(EstadoSesion.Finalizada)]
    [InlineData(EstadoSesion.Procesada)]
    [InlineData(EstadoSesion.Cancelada)]
    public void Reprogramar_YCancelar_SoloDesdeProgramada(EstadoSesion estado)
    {
        var s = EnEstado(estado);

        Assert.Throws<InvalidOperationException>(() => s.Reprogramar("Otro", Inicio, Inicio.AddMinutes(60), 10, 75m, false));
        Assert.Throws<InvalidOperationException>(() => s.Cancelar());
        Assert.Equal(estado, s.Estado);
    }

    [Fact]
    public void Cancelar_DesdeProgramada_EsEstadoFinal()
    {
        var s = Nueva();
        s.Cancelar();

        Assert.Equal(EstadoSesion.Cancelada, s.Estado);
        Assert.Throws<InvalidOperationException>(() => s.Iniciar(Inicio));
        Assert.Throws<InvalidOperationException>(() => s.Finalizar(Inicio));
        Assert.Throws<InvalidOperationException>(() => s.MarcarProcesada());
    }

    private static SesionClase EnEstado(EstadoSesion estado)
    {
        var s = Nueva();
        switch (estado)
        {
            case EstadoSesion.EnCurso:
                s.Iniciar(Inicio);
                break;
            case EstadoSesion.Finalizada:
                s.Iniciar(Inicio);
                s.Finalizar(Inicio.AddMinutes(30));
                break;
            case EstadoSesion.Procesada:
                s.Iniciar(Inicio);
                s.Finalizar(Inicio.AddMinutes(30));
                s.MarcarProcesada();
                break;
            case EstadoSesion.Cancelada:
                s.Cancelar();
                break;
        }

        Assert.Equal(estado, s.Estado);
        return s;
    }

    // ---------------------------------------------------------------- AuditoriaSesion

    [Fact]
    public void AuditoriaSesion_Valida_YLimites()
    {
        var a = new AuditoriaSesion(5, AccionAuditoriaSesion.Iniciada, 7, Inicio, new string('x', AuditoriaSesion.DetalleLongitudMaxima));
        Assert.Equal(4000, a.Detalle!.Length);
        Assert.Equal(AccionAuditoriaSesion.Iniciada, a.Accion);
        Assert.Null(new AuditoriaSesion(5, AccionAuditoriaSesion.Creada, 7, Inicio).Detalle);

        Assert.Throws<ArgumentException>(() => new AuditoriaSesion(5, AccionAuditoriaSesion.Creada, 7, Inicio, new string('x', 4001)));
        Assert.Throws<ArgumentException>(() => new AuditoriaSesion(5, AccionAuditoriaSesion.Creada, 7, DateTime.SpecifyKind(Inicio, DateTimeKind.Unspecified)));
        Assert.Throws<ArgumentException>(() => new AuditoriaSesion(5, AccionAuditoriaSesion.Creada, 7, DateTime.SpecifyKind(Inicio, DateTimeKind.Local)));
        Assert.Throws<ArgumentException>(() => new AuditoriaSesion(0, AccionAuditoriaSesion.Creada, 7, Inicio));
        Assert.Throws<ArgumentException>(() => new AuditoriaSesion(5, AccionAuditoriaSesion.Creada, 0, Inicio));
        Assert.Throws<ArgumentException>(() => new AuditoriaSesion(5, (AccionAuditoriaSesion)0, 7, Inicio));
        Assert.Throws<ArgumentException>(() => new AuditoriaSesion(5, (AccionAuditoriaSesion)9, 7, Inicio));
    }

    [Fact]
    public void AccionAuditoriaSesion_TieneExactamenteLosValoresDelContrato()
    {
        Assert.Equal(
            ["Creada=1", "Modificada=2", "Iniciada=3", "Finalizada=4", "Cancelada=5", "ParticipanteVinculado=6", "AsistenciaProcesada=7", "AsistenciaRecalculada=8"], // Fases 7 y 8
            Enum.GetValues<AccionAuditoriaSesion>().Select(v => $"{v}={(int)v}"));
    }

    // ---------------------------------------------------------------- Asignatura: parámetros predeterminados

    [Theory]
    [InlineData(-1, "75", false)]
    [InlineData(0, "0", true)]
    [InlineData(60, "100", true)]
    [InlineData(61, "75", false)]
    [InlineData(10, "-0.01", false)]
    [InlineData(10, "100.01", false)]
    [InlineData(10, "80.555", false)]
    [InlineData(10, "80.55", true)]
    public void Asignatura_ConfigurarParametrosAsistencia_Limites(int tolerancia, string porcentajeTexto, bool valido)
    {
        var porcentaje = decimal.Parse(porcentajeTexto, System.Globalization.CultureInfo.InvariantCulture);
        var a = new Asignatura("QA-1", "[QA] A", "QA", "2030-I", 1);
        Assert.Equal(10, a.ToleranciaMinutosPredeterminada);
        Assert.Equal(75m, a.PorcentajeMinimoPredeterminado);

        if (valido)
        {
            a.ConfigurarParametrosAsistencia(tolerancia, porcentaje);
            Assert.Equal(tolerancia, a.ToleranciaMinutosPredeterminada);
            Assert.Equal(porcentaje, a.PorcentajeMinimoPredeterminado);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => a.ConfigurarParametrosAsistencia(tolerancia, porcentaje));
            Assert.Equal(10, a.ToleranciaMinutosPredeterminada); // no queda a medias
            Assert.Equal(75m, a.PorcentajeMinimoPredeterminado);
        }
    }

    // ---------------------------------------------------------------- DetalleAuditoriaSesion

    [Fact]
    public void Detalle_Creada_ValoresInicialesEnUtc_YSerieSoloSiAplica()
    {
        var serie = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        var s = new SesionClase(1, "Programación \"Móvil\" <I>", Inicio, Inicio.AddMinutes(100), 12, 80.25m, true, serie);

        var d = Json(DetalleAuditoriaSesion.Creada(s, serie));

        Assert.Equal(["titulo", "inicioProgramadoUtc", "finProgramadoUtc", "toleranciaMinutos", "porcentajeMinimo", "parametrosPersonalizados", "serieId"], Claves(d));
        Assert.Equal("Programación \"Móvil\" <I>", d.GetProperty("titulo").GetString());
        Assert.Equal("2030-02-04T14:00:00Z", d.GetProperty("inicioProgramadoUtc").GetString());
        Assert.Equal("2030-02-04T15:40:00Z", d.GetProperty("finProgramadoUtc").GetString());
        Assert.Equal(12, d.GetProperty("toleranciaMinutos").GetInt32());
        Assert.Equal(80.25m, d.GetProperty("porcentajeMinimo").GetDecimal());
        Assert.True(d.GetProperty("parametrosPersonalizados").GetBoolean());
        Assert.Equal(serie, d.GetProperty("serieId").GetGuid());

        Assert.DoesNotContain("serieId", Claves(Json(DetalleAuditoriaSesion.Creada(Nueva(), null))));
    }

    [Fact]
    public void Detalle_FechasLeidasSinKind_SeEscribenConZ()
    {
        var sinKind = DateTime.SpecifyKind(Inicio, DateTimeKind.Unspecified);
        Assert.Equal("2030-02-04T14:00:00Z", Json(DetalleAuditoriaSesion.Iniciada(sinKind)).GetProperty("inicioRealUtc").GetString());
        Assert.Equal("2030-02-04T14:00:00Z", Json(DetalleAuditoriaSesion.Finalizada(sinKind)).GetProperty("finRealUtc").GetString());

        var m = Json(DetalleAuditoriaSesion.Modificada([new CambioSesion("inicioProgramadoUtc", sinKind, Inicio.AddHours(1))]));
        Assert.Equal("2030-02-04T14:00:00Z", m.GetProperty("inicioProgramadoUtc").GetProperty("antes").GetString());
        Assert.Equal("2030-02-04T15:00:00Z", m.GetProperty("inicioProgramadoUtc").GetProperty("despues").GetString());
    }

    [Fact]
    public void Detalle_Modificada_SoloCamposCambiados_ConAntesYDespues()
    {
        var s = Nueva();
        var cambios = s.Reprogramar("Nuevo título", Inicio.AddHours(1), Inicio.AddHours(2), 10, 80.5m, true);

        var d = Json(DetalleAuditoriaSesion.Modificada(cambios));

        Assert.Equal(["titulo", "inicioProgramadoUtc", "finProgramadoUtc", "porcentajeMinimo", "parametrosPersonalizados"], Claves(d));
        Assert.All(d.EnumerateObject(), p => Assert.Equal(["antes", "despues"], Claves(p.Value)));
        Assert.Equal("Sesión", d.GetProperty("titulo").GetProperty("antes").GetString());
        Assert.Equal("Nuevo título", d.GetProperty("titulo").GetProperty("despues").GetString());
        Assert.Equal(75m, d.GetProperty("porcentajeMinimo").GetProperty("antes").GetDecimal());
        Assert.Equal(80.5m, d.GetProperty("porcentajeMinimo").GetProperty("despues").GetDecimal());
        Assert.False(d.GetProperty("parametrosPersonalizados").GetProperty("antes").GetBoolean());
        Assert.True(d.GetProperty("parametrosPersonalizados").GetProperty("despues").GetBoolean());
    }

    [Fact]
    public void Detalle_Cancelada_MotivoONull_YElMasLargoCabeEn4000()
    {
        Assert.Equal(JsonValueKind.Null, Json(DetalleAuditoriaSesion.Cancelada(null)).GetProperty("motivo").ValueKind);
        Assert.Equal("Feriado", Json(DetalleAuditoriaSesion.Cancelada("Feriado")).GetProperty("motivo").GetString());

        // Peor caso: 500 caracteres que se escapan en JSON (comillas, < > & y de control).
        var motivo = string.Concat(Enumerable.Repeat("\"<>&\u0001", 100));
        var texto = DetalleAuditoriaSesion.Cancelada(motivo);
        Assert.True(texto.Length <= AuditoriaSesion.DetalleLongitudMaxima, $"Longitud {texto.Length}");
        Assert.Equal(motivo, Json(texto).GetProperty("motivo").GetString());

        // Letras con tilde legibles (no \uXXXX).
        Assert.Contains("Aula sin energía", DetalleAuditoriaSesion.Cancelada("Aula sin energía"), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- SesionesOptions

    [Theory]
    [InlineData("America/Tegucigalpa", 60, true)]
    [InlineData("Central America Standard Time", 0, true)]
    [InlineData("America/Tegucigalpa", 1440, true)]
    [InlineData("America/Tegucigalpa", -1, false)]
    [InlineData("America/Tegucigalpa", 1441, false)]
    [InlineData("Zona/Inexistente", 60, false)]
    [InlineData("", 60, false)]
    [InlineData("   ", 60, false)]
    public void SesionesOptions_Validacion(string zona, int anticipacion, bool valida)
    {
        var resultado = new SesionesOptionsValidator().Validate(null, new SesionesOptions { ZonaHoraria = zona, MinutosAnticipacionInicio = anticipacion });

        Assert.Equal(valida, resultado.Succeeded);
    }

    [Fact]
    public void SesionesOptions_PorDefecto()
    {
        var o = new SesionesOptions();

        Assert.Equal("America/Tegucigalpa", o.ZonaHoraria);
        Assert.Equal(60, o.MinutosAnticipacionInicio);
        Assert.Equal("Sesiones", SesionesOptions.SectionName);
        Assert.Equal(ValidateOptionsResult.Success, new SesionesOptionsValidator().Validate(null, o));
    }

    [Fact]
    public void RecursoBloqueo_TieneElFormatoDelContrato()
    {
        Assert.Equal("AulaCheck:Sesiones:Docente:42", SesionesClaseService.RecursoBloqueo(42));
        Assert.Equal(TimeSpan.FromSeconds(10), SesionesClaseService.EsperaBloqueo);
    }
}
