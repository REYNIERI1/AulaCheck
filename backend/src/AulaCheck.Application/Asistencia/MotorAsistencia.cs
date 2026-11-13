using AulaCheck.Domain.Enums;

namespace AulaCheck.Application.Asistencia;

/// <summary>
/// Parámetros de la sesión para el motor: el horario <b>real</b> (nunca el programado) y las reglas copiadas a la
/// sesión (nunca los predeterminados de la asignatura). Las fechas se interpretan como UTC.
/// </summary>
/// <param name="InicioRealUtc">Inicio real.</param>
/// <param name="FinRealUtc">Fin real (≥ inicio real).</param>
/// <param name="ToleranciaMinutos">Tolerancia de llegada de la sesión.</param>
/// <param name="PorcentajeMinimo">Porcentaje mínimo de conexión de la sesión.</param>
public sealed record ParametrosMotor(DateTime InicioRealUtc, DateTime FinRealUtc, int ToleranciaMinutos, decimal PorcentajeMinimo);

/// <summary>Intervalo de conexión de un estudiante (una participación). <c>SalidaUtc = null</c> si quedó abierto.</summary>
public sealed record IntervaloConexion(int EstudianteId, DateTime EntradaUtc, DateTime? SalidaUtc);

/// <summary>Resultado del motor para un estudiante. Las fechas tienen <c>Kind = Utc</c>.</summary>
/// <param name="EstudianteId">Estudiante.</param>
/// <param name="Estado">Estado automático (<c>Presente</c>, <c>Tarde</c> o <c>Ausente</c>; nunca <c>Justificado</c>).</param>
/// <param name="PrimeraEntradaUtc">Primera entrada ya recortada a la ventana, o <c>null</c> sin conexión.</param>
/// <param name="UltimaSalidaUtc">Última salida ya recortada a la ventana, o <c>null</c> sin conexión.</param>
/// <param name="MinutosConectado">Minutos conectado (intervalos unidos), con 2 decimales.</param>
/// <param name="PorcentajeConexion">Porcentaje de conexión (0–100), con 2 decimales.</param>
/// <param name="NumeroReconexiones">Intervalos unidos − 1 (mínimo 0).</param>
/// <param name="CodigoExplicacion">Código de la explicación (<see cref="CodigosAsistencia"/>).</param>
public sealed record CalculoAsistencia(
    int EstudianteId,
    EstadoAsistencia Estado,
    DateTime? PrimeraEntradaUtc,
    DateTime? UltimaSalidaUtc,
    decimal MinutosConectado,
    decimal PorcentajeConexion,
    int NumeroReconexiones,
    string CodigoExplicacion);

/// <summary>Resultado del motor: la duración real y una fila por estudiante del universo, ordenadas por Id.</summary>
public sealed record ResultadoMotor(decimal DuracionMinutos, IReadOnlyList<CalculoAsistencia> Filas);

/// <summary>
/// Motor de asistencia (Fase 8): función pura y determinista, sin dependencias externas ni reloj. Solo depende de la
/// sesión, del universo de estudiantes y de los intervalos de conexión.
/// </summary>
/// <remarks>
/// <list type="number">
/// <item>Ventana <c>[InicioReal, FinReal]</c>. Universo: matriculados (matrícula Activa) ∪ estudiantes con
/// participaciones.</item>
/// <item>Cada intervalo se recorta a la ventana (uno abierto se cierra en <c>FinReal</c>); los que quedan sin duración
/// se descartan. Los que se solapan o se tocan se unen (sin duplicar minutos).</item>
/// <item>Minutos = suma de los intervalos unidos, redondeada a 2 decimales. Porcentaje =
/// <c>min(100, round(conectado / duración × 100, 2))</c>, calculado con la duración exacta (sin redondeos
/// intermedios).</item>
/// <item>Estado (en este orden, comparaciones estrictas): sin duración → Ausente (<c>SESION_SIN_DURACION</c>); sin
/// conexión → Ausente (<c>SIN_CONEXION</c>); porcentaje &lt; mínimo → Ausente; primera entrada &gt; inicio +
/// tolerancia → Tarde; si no, Presente.</item>
/// </list>
/// </remarks>
public static class MotorAsistencia
{
    /// <summary>Calcula la asistencia de cada estudiante del universo.</summary>
    /// <param name="sesion">Horario real y reglas de la sesión.</param>
    /// <param name="matriculados">Estudiantes con matrícula Activa en la asignatura.</param>
    /// <param name="participaciones">Intervalos de conexión de la sesión (de cualquier estudiante).</param>
    /// <exception cref="ArgumentException">Si el fin real es anterior al inicio real o hay un intervalo con salida anterior a su entrada.</exception>
    public static ResultadoMotor Calcular(
        ParametrosMotor sesion,
        IEnumerable<int> matriculados,
        IEnumerable<IntervaloConexion> participaciones)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(matriculados);
        ArgumentNullException.ThrowIfNull(participaciones);

        var inicio = Utc(sesion.InicioRealUtc);
        var fin = Utc(sesion.FinRealUtc);
        if (fin < inicio)
        {
            throw new ArgumentException("El fin real no puede ser anterior al inicio real.", nameof(sesion));
        }

        var porEstudiante = new SortedDictionary<int, List<(DateTime Entrada, DateTime Salida)>>();
        foreach (var id in matriculados)
        {
            porEstudiante.TryAdd(id, []);
        }

        foreach (var p in participaciones)
        {
            ArgumentNullException.ThrowIfNull(p);
            var entrada = Utc(p.EntradaUtc);
            var salida = p.SalidaUtc is { } s ? Utc(s) : fin;
            if (salida < entrada)
            {
                throw new ArgumentException("Un intervalo tiene la salida anterior a la entrada.", nameof(participaciones));
            }

            if (!porEstudiante.TryGetValue(p.EstudianteId, out var lista))
            {
                lista = [];
                porEstudiante.Add(p.EstudianteId, lista);
            }

            // Recorte a la ventana; un intervalo sin duración dentro de ella no aporta conexión.
            var desde = entrada > inicio ? entrada : inicio;
            var hasta = salida < fin ? salida : fin;
            if (hasta > desde)
            {
                lista.Add((desde, hasta));
            }
        }

        var duracionTicks = (fin - inicio).Ticks;
        var filas = new List<CalculoAsistencia>(porEstudiante.Count);
        foreach (var (estudianteId, intervalos) in porEstudiante)
        {
            filas.Add(duracionTicks == 0
                ? new CalculoAsistencia(estudianteId, EstadoAsistencia.Ausente, null, null, 0m, 0m, 0, CodigosAsistencia.SesionSinDuracion)
                : CalcularEstudiante(sesion, estudianteId, Unir(intervalos), duracionTicks));
        }

        return new ResultadoMotor(Minutos(duracionTicks), filas);
    }

    /// <summary>
    /// Estado automático y código de explicación a partir de valores ya calculados (o guardados). Lo usan el motor y
    /// la explicación, así ambos coinciden siempre.
    /// </summary>
    /// <param name="sesion">Horario real y reglas de la sesión.</param>
    /// <param name="primeraEntradaUtc">Primera entrada recortada, o <c>null</c> sin conexión.</param>
    /// <param name="porcentajeConexion">Porcentaje de conexión (2 decimales).</param>
    public static (EstadoAsistencia Estado, string Codigo) Clasificar(ParametrosMotor sesion, DateTime? primeraEntradaUtc, decimal porcentajeConexion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var inicio = Utc(sesion.InicioRealUtc);
        if (Utc(sesion.FinRealUtc) <= inicio)
        {
            return (EstadoAsistencia.Ausente, CodigosAsistencia.SesionSinDuracion);
        }

        if (primeraEntradaUtc is not { } primera)
        {
            return (EstadoAsistencia.Ausente, CodigosAsistencia.SinConexion);
        }

        if (porcentajeConexion < sesion.PorcentajeMinimo)
        {
            return (EstadoAsistencia.Ausente, CodigosAsistencia.PorcentajeInsuficiente);
        }

        return Utc(primera) > inicio.AddMinutes(sesion.ToleranciaMinutos)
            ? (EstadoAsistencia.Tarde, CodigosAsistencia.LlegadaTardia)
            : (EstadoAsistencia.Presente, CodigosAsistencia.Cumple);
    }

    /// <summary>Duración real en minutos con 2 decimales (0 si el fin no es posterior al inicio).</summary>
    public static decimal DuracionMinutos(DateTime inicioRealUtc, DateTime finRealUtc)
    {
        var ticks = (Utc(finRealUtc) - Utc(inicioRealUtc)).Ticks;
        return ticks > 0 ? Minutos(ticks) : 0m;
    }

    private static CalculoAsistencia CalcularEstudiante(ParametrosMotor sesion, int estudianteId, List<(DateTime Entrada, DateTime Salida)> unidos, long duracionTicks)
    {
        if (unidos.Count == 0)
        {
            return new CalculoAsistencia(estudianteId, EstadoAsistencia.Ausente, null, null, 0m, 0m, 0, CodigosAsistencia.SinConexion);
        }

        var conectadoTicks = unidos.Sum(i => (i.Salida - i.Entrada).Ticks);
        var minutos = Math.Min(Minutos(conectadoTicks), Domain.Entities.Academico.Asistencia.MinutosMaximos);
        var porcentaje = Math.Min(100m, Math.Round((decimal)conectadoTicks * 100m / duracionTicks, 2, MidpointRounding.AwayFromZero));
        var primera = unidos[0].Entrada;
        var (estado, codigo) = Clasificar(sesion, primera, porcentaje);
        return new CalculoAsistencia(estudianteId, estado, primera, unidos[^1].Salida, minutos, porcentaje, unidos.Count - 1, codigo);
    }

    /// <summary>Une los intervalos que se solapan o se tocan; devuelve la lista ordenada.</summary>
    private static List<(DateTime Entrada, DateTime Salida)> Unir(List<(DateTime Entrada, DateTime Salida)> intervalos)
    {
        var unidos = new List<(DateTime Entrada, DateTime Salida)>(intervalos.Count);
        foreach (var actual in intervalos.OrderBy(i => i.Entrada).ThenBy(i => i.Salida))
        {
            if (unidos.Count > 0 && actual.Entrada <= unidos[^1].Salida)
            {
                var ultimo = unidos[^1];
                unidos[^1] = (ultimo.Entrada, actual.Salida > ultimo.Salida ? actual.Salida : ultimo.Salida);
            }
            else
            {
                unidos.Add(actual);
            }
        }

        return unidos;
    }

    private static decimal Minutos(long ticks)
        => Math.Round((decimal)ticks / TimeSpan.TicksPerMinute, 2, MidpointRounding.AwayFromZero);

    /// <summary>Las fechas leídas de SQL Server llegan con <c>Kind = Unspecified</c>, pero siempre son UTC.</summary>
    private static DateTime Utc(DateTime fecha)
        => fecha.Kind == DateTimeKind.Utc ? fecha : DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
}
