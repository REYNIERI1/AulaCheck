using System.Globalization;
using System.Reflection;
using System.Text;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Academico;
using AulaCheck.Application.Common;
using AulaCheck.Application.Reportes;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AulaCheck.UnitTests.Fase9;

/// <summary>
/// Fase 9: <see cref="EscritorCsv"/> (RFC 4180, BOM, CRLF, escape, inyección de fórmulas, cultura invariante y límite)
/// y <see cref="CalculadorIndicadores"/> (porcentajes, D2 y riesgo en el borde de 80,00 %).
/// </summary>
public sealed class ReportesPurasTests
{
    private static string Texto(byte[] csv)
    {
        Assert.Equal([0xEF, 0xBB, 0xBF], csv[..3]); // BOM UTF-8
        return Encoding.UTF8.GetString(csv, 3, csv.Length - 3);
    }

    [Fact]
    public void Csv_Bom_Crlf_TextosSiempreEntreComillas_YNumerosSinComillas()
    {
        var csv = Texto(EscritorCsv.Escribir(["A", "B", "C", "D", "E", "F"], [[ "x", 5, 80m, true, null, new DateTime(2026, 11, 9, 14, 0, 0, DateTimeKind.Utc) ]]));
        Assert.Equal("\"A\",\"B\",\"C\",\"D\",\"E\",\"F\"\r\n\"x\",5,80.00,true,,2026-11-09T14:00:00Z\r\n", csv);
    }

    [Theory]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("di \"hola\"", "\"di \"\"hola\"\"\"")]
    [InlineData("línea 1\nlínea 2", "\"línea 1\nlínea 2\"")]
    [InlineData("crlf\r\ninterno", "\"crlf\r\ninterno\"")]
    [InlineData("Ñandú Pérez", "\"Ñandú Pérez\"")]
    [InlineData("", "\"\"")]
    [InlineData("=SUM(A1:A9)", "\"'=SUM(A1:A9)\"")]
    [InlineData("+cmd", "\"'+cmd\"")]
    [InlineData("-2+3", "\"'-2+3\"")]
    [InlineData("@HYPERLINK(\"x\")", "\"'@HYPERLINK(\"\"x\"\")\"")]
    [InlineData("\tTab", "\"'\tTab\"")]
    [InlineData("\rCR", "\"'\rCR\"")]
    [InlineData("a=b", "\"a=b\"")] // solo se protege el primer carácter
    public void Csv_Escape_EInyeccionDeFormulas(string valor, string esperado)
    {
        Assert.Equal(esperado, EscritorCsv.Campo(valor));
    }

    [Fact]
    public void Csv_CulturaInvariante_AunqueElHiloUseComaDecimal()
    {
        var cultura = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-HN") { NumberFormat = { NumberDecimalSeparator = ",", NumberGroupSeparator = "." } };
            Assert.Equal("1234.50", EscritorCsv.Campo(1234.5m));
            Assert.Equal("66.67", EscritorCsv.Campo(66.666m));
            Assert.Equal("12345", EscritorCsv.Campo(12345));
            Assert.Equal("2026-01-02T03:04:05Z", EscritorCsv.Campo(DateTime.SpecifyKind(new DateTime(2026, 1, 2, 3, 4, 5), DateTimeKind.Unspecified)));
        }
        finally
        {
            CultureInfo.CurrentCulture = cultura;
        }
    }

    [Fact]
    public void Csv_Limite_10000Si_10001No_YFilasDeLongitudDistinta()
    {
        var diezMil = Enumerable.Range(0, 10_000).Select(i => (IReadOnlyList<object?>)[i]).ToList();
        var csv = Texto(EscritorCsv.Escribir(["N"], diezMil));
        Assert.Equal(10_001, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Throws<InvalidOperationException>(() => EscritorCsv.Escribir(["N"], diezMil.Append([1])));
        Assert.Throws<ArgumentException>(() => EscritorCsv.Escribir(["A", "B"], [["solo uno"]]));
        Assert.Equal("text/csv; charset=utf-8", EscritorCsv.TipoContenido);
    }

    // ---------- Indicadores

    private static RegistroIndicador R(EstadoAsistencia e, decimal pct = 100m, decimal min = 100m) => new(e, pct, min);

    [Fact]
    public void Indicadores_CifrasExactas_YRiesgoEnElBorde()
    {
        // 4 de 5 (Presente o Tarde) = 80,00 %: NO está en riesgo (comparación estricta).
        var borde = CalculadorIndicadores.Calcular(
            [R(EstadoAsistencia.Tarde, 80m, 80m), R(EstadoAsistencia.Presente), R(EstadoAsistencia.Ausente, 60m, 60m), R(EstadoAsistencia.Presente), R(EstadoAsistencia.Presente)],
            80m);
        Assert.Equal((5, 3, 1, 1, 0, 80.00m, 80.00m, 88.00m, 440.00m, false), (borde.Sesiones, borde.Presentes, borde.Tardes, borde.Ausentes, borde.Justificados, borde.PorcentajeAsistencia, borde.PorcentajeAsistenciaConJustificados, borde.PromedioConexion, borde.MinutosConectados, borde.EnRiesgo));

        // 2 de 3 = 66,666… → 66,67 (en riesgo); con un justificado, 100.
        var r = CalculadorIndicadores.Calcular([R(EstadoAsistencia.Presente), R(EstadoAsistencia.Tarde), R(EstadoAsistencia.Justificado, 0m, 0m)], 80m);
        Assert.Equal((66.67m, 100.00m, true), (r.PorcentajeAsistencia, r.PorcentajeAsistenciaConJustificados, r.EnRiesgo));
        Assert.Equal(66.67m, r.PromedioConexion);

        // 0 sesiones: todo 0 y sin riesgo.
        var cero = CalculadorIndicadores.Calcular([], 80m);
        Assert.Equal((0, 0.00m, 0.00m, 0.00m, false), (cero.Sesiones, cero.PorcentajeAsistencia, cero.PromedioConexion, cero.MinutosConectados, cero.EnRiesgo));
        Assert.Equal("0.00", cero.PorcentajeAsistencia.ToString(CultureInfo.InvariantCulture)); // 2 decimales fijos

        // Umbral configurable.
        Assert.False(CalculadorIndicadores.Calcular([R(EstadoAsistencia.Presente), R(EstadoAsistencia.Ausente)], 50m).EnRiesgo);
        Assert.True(CalculadorIndicadores.Calcular([R(EstadoAsistencia.Presente), R(EstadoAsistencia.Ausente)], 50.01m).EnRiesgo);
    }

    [Fact]
    public void D2_RedondeoYEscala()
    {
        Assert.Equal("80.00", CalculadorIndicadores.D2(80m).ToString(CultureInfo.InvariantCulture));
        Assert.Equal("0.01", CalculadorIndicadores.D2(0.005m).ToString(CultureInfo.InvariantCulture));
        Assert.Equal("33.33", CalculadorIndicadores.Porcentaje(1, 3).ToString(CultureInfo.InvariantCulture));
    }

    // ---------- LIMITE_EXPORTACION con el servicio real y un repositorio falso (10 000 / 10 001 registros)

    /// <summary>Repositorio de reportes en memoria con N registros de un estudiante.</summary>
    private sealed class RegistrosFalsos(int n) : IReportesRepository
    {
        private static readonly DateTime T = new(2031, 1, 6, 14, 0, 0, DateTimeKind.Utc);

        public Task<AsignaturaReporte?> ObtenerAsignaturaAsync(int asignaturaId, CancellationToken cancellationToken = default)
            => Task.FromResult<AsignaturaReporte?>(new AsignaturaReporte(asignaturaId, "QA-1", "[QA] A", "QA", "2031-I", 1));

        public Task<IReadOnlyList<AsignaturaReporte>> ObtenerAsignaturasAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AsignaturaReporte>>(ids.Select(i => new AsignaturaReporte(i, "QA-1", "[QA] A", "QA", "2031-I", 1)).ToList());

        public Task<IReadOnlyList<RegistroReporte>> ListarRegistrosAsync(FiltroRegistrosReporte filtro, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RegistroReporte>>(Enumerable.Range(0, n)
                .Select(i => new RegistroReporte(i + 1, 7, "[QA] S", T.AddHours(i), T.AddHours(i).AddMinutes(60), 10, 75m, 5, EstadoAsistencia.Presente, T.AddHours(i), 60m, 100m, false))
                .ToList());

        public Task<IReadOnlyDictionary<int, EstudianteReporte>> ObtenerEstudiantesAsync(IReadOnlyCollection<int> ids, int asignaturaId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<int, EstudianteReporte>>(ids.ToDictionary(i => i, i => new EstudianteReporte(i, "QA-5", "[QA] E", true)));

        public Task<EstudianteReporte?> ObtenerEstudianteAsync(int estudianteId, CancellationToken cancellationToken = default)
            => Task.FromResult<EstudianteReporte?>(new EstudianteReporte(estudianteId, "QA-5", "[QA] E", true));

        public Task<IReadOnlyList<int>> ListarAsignaturasConMatriculaActivaAsync(int estudianteId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<int>>([7]);
    }

    /// <summary>Proxy que falla ante cualquier llamada (para dependencias que el camino probado no usa).</summary>
    public class Ninguna : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException("QA: no esperado " + targetMethod?.Name);
    }

    [Theory]
    [InlineData(10_000, true)]
    [InlineData(10_001, false)]
    public async Task HistorialCsv_LimiteDeExportacion(int registros, bool permitido)
    {
        var servicio = new ReportesService(
            new RegistrosFalsos(registros),
            DispatchProxy.Create<IAsistenciasRepository, Ninguna>(),
            null!,
            DispatchProxy.Create<IPerfilesAcademicos, Ninguna>(),
            Options.Create(new ReportesOptions()),
            TimeProvider.System,
            NullLogger<ReportesService>.Instance);

        var r = await servicio.HistorialCsvAsync(5, null, new RangoReporte(null, null), new Solicitante(1, RolUsuario.Administrador));

        if (permitido)
        {
            Assert.True(r.EsCorrecto, r.Detalle);
            Assert.Equal((10_000, "historial-asistencia-estudiante-5.csv"), (r.Valor!.Filas, r.Valor.NombreArchivo));
        }
        else
        {
            Assert.Equal((TipoResultado.NoProcesable, "LIMITE_EXPORTACION"), (r.Tipo, r.Codigo));
        }
    }
}
