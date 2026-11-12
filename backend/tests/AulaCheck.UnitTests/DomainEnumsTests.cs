using AulaCheck.Domain.Enums;

namespace AulaCheck.UnitTests;

/// <summary>Verifica que los enums del dominio tengan exactamente los nombres y valores esperados.</summary>
public class DomainEnumsTests
{
    private static IReadOnlyDictionary<string, int> AsDictionary<TEnum>()
        where TEnum : struct, Enum
        => Enum.GetValues<TEnum>().ToDictionary(v => v.ToString(), v => Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void RolUsuario_TieneExactamenteLosValoresEsperados()
    {
        var esperado = new Dictionary<string, int>
        {
            ["Docente"] = 1,
            ["Estudiante"] = 2,
            ["Administrador"] = 3,
        };

        Assert.Equal(esperado, AsDictionary<RolUsuario>());
    }

    [Fact]
    public void EstadoAsistencia_TieneExactamenteLosValoresEsperados()
    {
        var esperado = new Dictionary<string, int>
        {
            ["Presente"] = 1,
            ["Tarde"] = 2,
            ["Ausente"] = 3,
            ["Justificado"] = 4,
        };

        Assert.Equal(esperado, AsDictionary<EstadoAsistencia>());
    }

    [Fact]
    public void EstadoSesion_TieneExactamenteLosValoresEsperados()
    {
        var esperado = new Dictionary<string, int>
        {
            ["Programada"] = 1,
            ["EnCurso"] = 2,
            ["Finalizada"] = 3,
            ["Procesada"] = 4,
            ["Cancelada"] = 5, // Fase 6
        };

        Assert.Equal(esperado, AsDictionary<EstadoSesion>());
    }

    [Theory]
    [InlineData(typeof(RolUsuario))]
    [InlineData(typeof(EstadoAsistencia))]
    [InlineData(typeof(EstadoSesion))]
    public void Enums_NoUsanCeroComoValorValido(Type enumType)
    {
        Assert.False(Enum.IsDefined(enumType, 0));
    }
}
