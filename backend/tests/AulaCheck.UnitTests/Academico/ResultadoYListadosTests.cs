using System.Reflection;
using AulaCheck.Application.Common;
using AulaCheck.Infrastructure.Persistence;

namespace AulaCheck.UnitTests.Academico;

/// <summary>
/// Fase 4 (parte B): <see cref="Resultado{T}"/>, <see cref="Paginacion"/> y el patrón LIKE con escape de comodines
/// (<c>Listados.PatronContiene</c>, interno de Infrastructure; se invoca por reflexión).
/// </summary>
public sealed class ResultadoYListadosTests
{
    private static string PatronContiene(string texto)
    {
        var tipo = typeof(AulaCheckDbContext).Assembly.GetType("AulaCheck.Infrastructure.Repositories.Listados", throwOnError: true)!;
        var metodo = tipo.GetMethod("PatronContiene", BindingFlags.Public | BindingFlags.Static)!;
        return (string)metodo.Invoke(null, [texto])!;
    }

    [Theory]
    [InlineData("abc", "%abc%")]
    [InlineData("50%", "%50\\%%")]
    [InlineData("a_b", "%a\\_b%")]
    [InlineData("[x]", "%\\[x]%")]
    [InlineData("c:\\ruta", "%c:\\\\ruta%")]
    [InlineData("\\%", "%\\\\\\%%")]
    [InlineData("%_[", "%\\%\\_\\[%")]
    public void PatronContiene_EscapaComodinesYElPropioEscape(string texto, string esperado)
    {
        Assert.Equal(esperado, PatronContiene(texto));
    }

    [Fact]
    public void Paginacion_Constantes_DelContrato()
    {
        Assert.Equal(20, Paginacion.TamanoPorDefecto);
        Assert.Equal(100, Paginacion.TamanoMaximo);
        Assert.Equal(100, Paginacion.BuscarMaxLength);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(" \t ", null)]
    [InlineData("  x y  ", "x y")]
    public void Paginacion_NormalizarBusqueda(string? entrada, string? esperado)
        => Assert.Equal(esperado, Paginacion.NormalizarBusqueda(entrada));

    [Fact]
    public void Pagina_Vacia()
    {
        var p = Pagina<int>.Vacia(3, 10);

        Assert.Empty(p.Items);
        Assert.Equal((0, 3, 10), (p.Total, p.NumeroPagina, p.Tamano));
    }

    [Fact]
    public void Resultado_ValidacionDesdeArgumentException_ClaveEnMayusculaYSinSufijo()
    {
        var r = Resultado<int>.Validacion(new ArgumentException("El campo 'codigo' es obligatorio.", "codigo"));

        Assert.Equal(TipoResultado.Validacion, r.Tipo);
        Assert.False(r.EsCorrecto);
        Assert.Equal("Uno o más datos no son válidos.", r.Detalle);
        var (clave, mensajes) = Assert.Single(r.Errores);
        Assert.Equal("Codigo", clave);
        Assert.Equal(["El campo 'codigo' es obligatorio."], mensajes);
    }

    [Fact]
    public void Resultado_ValidacionSinParamName_ClaveVacia()
    {
        var r = Resultado<int>.Validacion(new ArgumentException("x"));

        Assert.Equal(string.Empty, Assert.Single(r.Errores).Key);
    }

    [Fact]
    public void Resultado_ValidacionNula_Lanza()
        => Assert.Throws<ArgumentNullException>(() => Resultado<int>.Validacion((ArgumentException)null!));

    [Fact]
    public void Resultado_Correctos_YComo()
    {
        Assert.True(Resultado<int>.Ok(1).EsCorrecto);
        Assert.True(Resultado<int>.Creado(1).EsCorrecto);
        Assert.Empty(Resultado<int>.Ok(1).Errores);
        Assert.Throws<InvalidOperationException>(() => Resultado<int>.Ok(1).Como<string>());

        var conflicto = Resultado<int>.Conflicto("dup").Como<string>();
        Assert.Equal((TipoResultado.Conflicto, "dup"), (conflicto.Tipo, conflicto.Detalle));
        Assert.Equal(TipoResultado.NoEncontrado, Resultado<int>.NoEncontrado("n").Tipo);
        Assert.Equal(TipoResultado.NoProcesable, Resultado<int>.NoProcesable("p").Tipo);
    }
}
