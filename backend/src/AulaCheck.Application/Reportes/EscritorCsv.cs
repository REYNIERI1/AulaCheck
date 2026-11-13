using System.Globalization;
using System.Text;

namespace AulaCheck.Application.Reportes;

/// <summary>
/// Escritor de CSV (Fase 9): puro y reutilizable. RFC 4180, UTF-8 con BOM (para Excel), separador <c>,</c>, punto
/// decimal, fin de línea CRLF y cultura invariante.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Los textos se escapan <b>siempre</b>: van entre comillas y las comillas internas se duplican (así una coma,
/// una comilla o un salto de línea nunca rompen la fila).</item>
/// <item>Protección contra la inyección de fórmulas: un texto que empieza por <c>=</c>, <c>+</c>, <c>-</c>,
/// <c>@</c>, tabulador o retorno de carro se antepone con <c>'</c>.</item>
/// <item>Números con punto decimal; <c>decimal</c> con 2 decimales fijos; fechas UTC en ISO 8601 con <c>Z</c>;
/// booleanos <c>true</c>/<c>false</c>; <c>null</c> como campo vacío.</item>
/// </list>
/// </remarks>
public static class EscritorCsv
{
    /// <summary>Máximo de filas de datos de una exportación (más → 422 <c>LIMITE_EXPORTACION</c>).</summary>
    public const int MaxFilas = 10_000;

    /// <summary>Tipo MIME de la respuesta.</summary>
    public const string TipoContenido = "text/csv; charset=utf-8";

    private static readonly UTF8Encoding Utf8ConBom = new(encoderShouldEmitUTF8Identifier: true);

    private static readonly char[] InicioFormula = ['=', '+', '-', '@', '\t', '\r'];

    /// <summary>Escribe el CSV: encabezados y filas. Devuelve los bytes con BOM.</summary>
    /// <param name="encabezados">Encabezados (textos).</param>
    /// <param name="filas">Filas de valores (<c>string</c>, <c>int</c>, <c>long</c>, <c>decimal</c>, <c>bool</c>, <c>DateTime</c> o <c>null</c>).</param>
    /// <exception cref="ArgumentException">Si una fila no tiene el mismo número de campos que los encabezados.</exception>
    /// <exception cref="InvalidOperationException">Si hay más de <see cref="MaxFilas"/> filas.</exception>
    public static byte[] Escribir(IReadOnlyList<string> encabezados, IEnumerable<IReadOnlyList<object?>> filas)
    {
        ArgumentNullException.ThrowIfNull(encabezados);
        ArgumentNullException.ThrowIfNull(filas);

        var sb = new StringBuilder();
        Fila(sb, encabezados.Cast<object?>().ToList());
        var contador = 0;
        foreach (var fila in filas)
        {
            ArgumentNullException.ThrowIfNull(fila);
            if (fila.Count != encabezados.Count)
            {
                throw new ArgumentException("Cada fila debe tener tantos campos como encabezados.", nameof(filas));
            }

            if (++contador > MaxFilas)
            {
                throw new InvalidOperationException($"La exportación supera el máximo de {MaxFilas} filas.");
            }

            Fila(sb, fila);
        }

        var preambulo = Utf8ConBom.GetPreamble();
        var cuerpo = Utf8ConBom.GetBytes(sb.ToString());
        var resultado = new byte[preambulo.Length + cuerpo.Length];
        preambulo.CopyTo(resultado, 0);
        cuerpo.CopyTo(resultado, preambulo.Length);
        return resultado;
    }

    /// <summary>Representación de un valor como campo CSV (ya escapado).</summary>
    public static string Campo(object? valor)
        => valor switch
        {
            null => string.Empty,
            string s => Texto(s),
            bool b => b ? "true" : "false",
            decimal m => CalculadorIndicadores.D2(m).ToString(CultureInfo.InvariantCulture),
            DateTime d => (d.Kind == DateTimeKind.Utc ? d : DateTime.SpecifyKind(d, DateTimeKind.Utc))
                .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            int i => i.ToString(CultureInfo.InvariantCulture),
            long l => l.ToString(CultureInfo.InvariantCulture),
            IFormattable f => Texto(f.ToString(null, CultureInfo.InvariantCulture)),
            _ => Texto(valor.ToString() ?? string.Empty),
        };

    private static void Fila(StringBuilder sb, IReadOnlyList<object?> valores)
    {
        for (var i = 0; i < valores.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(Campo(valores[i]));
        }

        sb.Append("\r\n");
    }

    private static string Texto(string texto)
    {
        var seguro = texto.Length > 0 && Array.IndexOf(InicioFormula, texto[0]) >= 0 ? "'" + texto : texto;
        return "\"" + seguro.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
