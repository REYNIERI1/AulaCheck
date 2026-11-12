using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Sesiones;

namespace AulaCheck.UnitTests.Sesiones;

/// <summary>
/// Fase 6: solapamiento de horarios con intervalos semiabiertos <c>[inicio, fin)</c> (casos tabulados) y mensaje del
/// 409 <c>CONFLICTO_HORARIO</c>.
/// </summary>
public sealed class ConflictosHorarioTests
{
    private static readonly DateTime Dia = new(2030, 3, 4, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Sesión existente: [10:00, 11:00).</summary>
    private static readonly HorarioSesion Existente = new(77, 5, Dia.AddHours(10), Dia.AddHours(11));

    private static IntervaloUtc I(string desde, string hasta)
        => new(Dia + TimeSpan.Parse(desde, System.Globalization.CultureInfo.InvariantCulture), Dia + TimeSpan.Parse(hasta, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("09:00", "10:00", false)] // termina justo cuando empieza la existente (fin == inicio): NO choca
    [InlineData("11:00", "12:00", false)] // empieza justo cuando termina la existente: NO choca
    [InlineData("08:00", "09:59", false)] // antes
    [InlineData("11:01", "12:00", false)] // después
    [InlineData("09:30", "10:30", true)] // solapamiento parcial por la izquierda
    [InlineData("10:30", "11:30", true)] // solapamiento parcial por la derecha
    [InlineData("10:15", "10:45", true)] // contenida
    [InlineData("09:00", "12:00", true)] // contiene a la existente
    [InlineData("10:00", "11:00", true)] // idéntica
    [InlineData("10:00", "10:15", true)] // mismo inicio, más corta
    [InlineData("10:45", "11:00", true)] // mismo fin
    [InlineData("09:45", "10:01", true)] // un minuto dentro
    [InlineData("10:59", "11:30", true)] // un minuto dentro por la derecha
    public void Solapamiento_IntervalosSemiabiertos(string desde, string hasta, bool choca)
    {
        var conflictos = ConflictosHorario.Buscar([I(desde, hasta)], [Existente]);

        Assert.Equal(choca, conflictos.Count > 0);
        Assert.Equal(choca, I(desde, hasta).SeSolapaCon(Existente.InicioProgramadoUtc, Existente.FinProgramadoUtc));
    }

    [Fact]
    public void Borde_AUnTick()
    {
        var antes = new IntervaloUtc(Dia.AddHours(9), Dia.AddHours(10));
        var unTickDentro = new IntervaloUtc(Dia.AddHours(9), Dia.AddHours(10).AddTicks(1));

        Assert.Empty(ConflictosHorario.Buscar([antes], [Existente]));
        Assert.Single(ConflictosHorario.Buscar([unTickDentro], [Existente]));
    }

    [Fact]
    public void Recurrencia_EnumeraTodosLosPares_EnOrdenCronologico()
    {
        var existentes = new[]
        {
            new HorarioSesion(3, 1, Dia.AddDays(7).AddHours(10), Dia.AddDays(7).AddHours(11)),
            new HorarioSesion(2, 1, Dia.AddHours(10).AddMinutes(30), Dia.AddHours(12)),
            Existente,
        };
        var solicitados = new[] { I("10:00", "11:00"), new IntervaloUtc(Dia.AddDays(7).AddHours(10), Dia.AddDays(7).AddHours(11)), new IntervaloUtc(Dia.AddDays(14).AddHours(10), Dia.AddDays(14).AddHours(11)) };

        var conflictos = ConflictosHorario.Buscar(solicitados.Reverse(), existentes);

        Assert.Equal([77, 2, 3], conflictos.Select(c => c.Existente.Id));
        Assert.Equal(solicitados[0], conflictos[0].Solicitado);
        Assert.Equal(solicitados[1], conflictos[2].Solicitado);
    }

    [Fact]
    public void Mensaje_IncluyeIdYHorarios_SinDatosPersonales_YMaximoVeinte()
    {
        var existentes = Enumerable.Range(1, 25)
            .Select(i => new HorarioSesion(1000 + i, 9, Dia.AddDays(i).AddHours(10), Dia.AddDays(i).AddHours(11)))
            .ToList();
        var solicitados = existentes.Select(e => new IntervaloUtc(e.InicioProgramadoUtc, e.FinProgramadoUtc)).ToList();
        var conflictos = ConflictosHorario.Buscar(solicitados, existentes);
        Assert.Equal(25, conflictos.Count);

        var mensaje = ConflictosHorario.Mensaje(conflictos, incluirSolicitado: true);

        Assert.Contains("sesión 1001 (2030-03-05T10:00:00Z – 2030-03-05T11:00:00Z)", mensaje, StringComparison.Ordinal);
        Assert.Contains("sesión 1020", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("sesión 1021", mensaje, StringComparison.Ordinal);
        Assert.Contains("y 5 más", mensaje, StringComparison.Ordinal);
        Assert.EndsWith("; y 5 más. Consulte las sesiones antes de reintentar.", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("No se creó", mensaje, StringComparison.Ordinal); // O6-1: el texto ya no afirma que no se creó nada
        Assert.DoesNotContain("@", mensaje, StringComparison.Ordinal);

        var individual = ConflictosHorario.Mensaje([conflictos[0]], incluirSolicitado: false);
        Assert.Equal(
            "El horario se solapa con otras sesiones no canceladas del mismo docente: sesión 1001 (2030-03-05T10:00:00Z – 2030-03-05T11:00:00Z). Consulte las sesiones antes de reintentar.",
            individual);
    }

    /// <summary>O6-1 (cerrada): textos de los 409 del contrato; ninguno afirma que no se creó nada.</summary>
    [Fact]
    public void Mensajes409_TextosDelContrato()
    {
        Assert.Equal(
            "Hay otra operación en curso sobre las sesiones de este docente, o la asignatura cambió de docente. Consulte las sesiones antes de reintentar.",
            SesionesClaseService.MensajeOperacionConcurrente);
        Assert.EndsWith("Consulte las sesiones antes de reintentar.", SesionesClaseService.MensajeConflictoIndice, StringComparison.Ordinal);
        Assert.DoesNotContain("No se creó", SesionesClaseService.MensajeConflictoIndice, StringComparison.Ordinal);
    }

    [Fact]
    public void FechasSinKind_SeTratanComoUtcEnElMensaje()
    {
        var sinKind = new HorarioSesion(5, 1, DateTime.SpecifyKind(Dia.AddHours(10), DateTimeKind.Unspecified), DateTime.SpecifyKind(Dia.AddHours(11), DateTimeKind.Unspecified));
        var conflictos = ConflictosHorario.Buscar([I("10:00", "11:00")], [sinKind]);

        Assert.Contains("2030-03-04T10:00:00Z", ConflictosHorario.Mensaje(conflictos, false), StringComparison.Ordinal);
    }
}
