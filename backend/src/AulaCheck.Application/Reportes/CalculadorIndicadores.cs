using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Reportes;

/// <summary>Fila de asistencia que entra al cálculo de indicadores.</summary>
public sealed record RegistroIndicador(EstadoAsistencia Estado, decimal PorcentajeConexion, decimal MinutosConectado);

/// <summary>
/// Indicadores de asistencia de un conjunto de filas (Fase 9). Todas las cifras tienen 2 decimales fijos
/// (<c>100.00</c>); con 0 sesiones, los porcentajes son 0.
/// </summary>
public sealed record Indicadores(
    int Sesiones,
    int Presentes,
    int Tardes,
    int Ausentes,
    int Justificados,
    decimal PorcentajeAsistencia,
    decimal PorcentajeAsistenciaConJustificados,
    decimal PromedioConexion,
    decimal MinutosConectados,
    bool EnRiesgo);

/// <summary>
/// Calculador de indicadores (Fase 9): función pura y determinista, sin dependencias externas.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>porcentajeAsistencia = (presentes + tardes) / sesiones × 100</c>.</item>
/// <item><c>porcentajeAsistenciaConJustificados = (presentes + tardes + justificados) / sesiones × 100</c>.</item>
/// <item><c>promedioConexion</c> = media de <c>PorcentajeConexion</c>; <c>minutosConectados</c> = suma.</item>
/// <item><c>enRiesgo = sesiones &gt; 0 &amp;&amp; porcentajeAsistencia &lt; umbral</c> (comparación estricta, con el
/// porcentaje ya redondeado a 2 decimales).</item>
/// </list>
/// </remarks>
public static class CalculadorIndicadores
{
    /// <summary>Calcula los indicadores de las filas con el umbral de riesgo indicado.</summary>
    public static Indicadores Calcular(IEnumerable<RegistroIndicador> registros, decimal umbralRiesgo)
    {
        ArgumentNullException.ThrowIfNull(registros);
        int sesiones = 0, presentes = 0, tardes = 0, ausentes = 0, justificados = 0;
        decimal sumaConexion = 0m, minutos = 0m;
        foreach (var r in registros)
        {
            ArgumentNullException.ThrowIfNull(r);
            sesiones++;
            sumaConexion += r.PorcentajeConexion;
            minutos += r.MinutosConectado;
            switch (r.Estado)
            {
                case EstadoAsistencia.Presente:
                    presentes++;
                    break;
                case EstadoAsistencia.Tarde:
                    tardes++;
                    break;
                case EstadoAsistencia.Ausente:
                    ausentes++;
                    break;
                case EstadoAsistencia.Justificado:
                    justificados++;
                    break;
            }
        }

        var porcentaje = Porcentaje(presentes + tardes, sesiones);
        return new Indicadores(
            sesiones,
            presentes,
            tardes,
            ausentes,
            justificados,
            porcentaje,
            Porcentaje(presentes + tardes + justificados, sesiones),
            sesiones == 0 ? D2(0m) : D2(sumaConexion / sesiones),
            D2(minutos),
            sesiones > 0 && porcentaje < umbralRiesgo);
    }

    /// <summary><c>parte / total × 100</c> con 2 decimales fijos; 0 si <paramref name="total"/> es 0.</summary>
    public static decimal Porcentaje(int parte, int total)
        => total == 0 ? D2(0m) : D2(parte * 100m / total);

    /// <summary>
    /// Redondea a 2 decimales (lejos del cero en el punto medio) y fija la escala en 2 (<c>100</c> → <c>100.00</c>),
    /// igual que la Fase 8.
    /// </summary>
    public static decimal D2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero) + 0.00m;
}
