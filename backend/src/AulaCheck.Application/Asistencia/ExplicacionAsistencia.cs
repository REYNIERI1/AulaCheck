using System.Globalization;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Asistencia;

/// <summary>Explicación de una fila de asistencia: código estable y texto en español.</summary>
/// <param name="Codigo">Uno de los códigos de explicación de <see cref="CodigosAsistencia"/>.</param>
/// <param name="Texto">Texto con las cifras (2 decimales, coma decimal).</param>
public sealed record Explicacion(string Codigo, string Texto);

/// <summary>Valores guardados de una fila que necesita la explicación.</summary>
/// <param name="Estado">Estado vigente.</param>
/// <param name="EsAjusteManual">Si el estado lo fijó un ajuste manual.</param>
/// <param name="PrimeraEntradaUtc">Primera entrada recortada, o <c>null</c>.</param>
/// <param name="MinutosConectado">Minutos conectado.</param>
/// <param name="PorcentajeConexion">Porcentaje de conexión.</param>
public sealed record ValoresExplicacion(
    EstadoAsistencia Estado,
    bool EsAjusteManual,
    DateTime? PrimeraEntradaUtc,
    decimal MinutosConectado,
    decimal PorcentajeConexion);

/// <summary>
/// Genera la explicación <b>derivada de los valores guardados</b> (Fase 8): no se persiste (la columna
/// <c>Observacion</c> no se usa). Es determinista e independiente de la cultura del servidor. Nunca incluye datos
/// personales ni el motivo de los ajustes.
/// </summary>
public static class ExplicacionAsistencia
{
    private static readonly NumberFormatInfo Formato = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = string.Empty,
        NegativeSign = "-",
    };

    /// <summary>Explicación de una fila con los parámetros de su sesión.</summary>
    public static Explicacion Generar(ParametrosMotor sesion, ValoresExplicacion valores)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(valores);

        var (estadoAutomatico, codigo) = MotorAsistencia.Clasificar(sesion, valores.PrimeraEntradaUtc, valores.PorcentajeConexion);
        var texto = TextoAutomatico(sesion, valores, codigo);
        if (!valores.EsAjusteManual)
        {
            return new Explicacion(codigo, texto);
        }

        return new Explicacion(
            CodigosAsistencia.AjusteManual,
            $"Estado ajustado manualmente a {valores.Estado}. Cálculo automático: {estadoAutomatico} ({codigo}). {texto}");
    }

    private static string TextoAutomatico(ParametrosMotor sesion, ValoresExplicacion v, string codigo)
    {
        var duracion = MotorAsistencia.DuracionMinutos(sesion.InicioRealUtc, sesion.FinRealUtc);
        var conexion = $"Conexión del {N(v.PorcentajeConexion)} % (mínimo {N(sesion.PorcentajeMinimo)} %): {N(v.MinutosConectado)} de {N(duracion)} min.";
        switch (codigo)
        {
            case CodigosAsistencia.SesionSinDuracion:
                return "La sesión no tuvo duración real (el inicio y el fin reales coinciden): no se pudo medir la conexión.";
            case CodigosAsistencia.SinConexion:
                return $"No se registró conexión durante la sesión (0,00 % de {N(duracion)} min).";
            case CodigosAsistencia.PorcentajeInsuficiente:
                return conexion;
            case CodigosAsistencia.LlegadaTardia:
                var retraso = MinutosEntre(sesion.InicioRealUtc, v.PrimeraEntradaUtc!.Value);
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"Llegó {N(retraso)} min después del inicio (tolerancia {sesion.ToleranciaMinutos} min). {conexion}");
            default:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"{conexion} Llegada dentro de la tolerancia de {sesion.ToleranciaMinutos} min.");
        }
    }

    private static decimal MinutosEntre(DateTime desde, DateTime hasta)
        => Math.Round((decimal)(hasta - desde).Ticks / TimeSpan.TicksPerMinute, 2, MidpointRounding.AwayFromZero);

    private static string N(decimal valor) => valor.ToString("0.00", Formato);
}
