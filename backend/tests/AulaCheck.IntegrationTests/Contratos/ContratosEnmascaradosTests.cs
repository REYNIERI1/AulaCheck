using AulaCheck.Api.Contracts;

namespace AulaCheck.IntegrationTests.Contratos;

/// <summary>
/// REGRESIÓN D-B1 (docs/qa/fase-4b-resultados.md): el <c>ToString()</c> de los records de la API que llevan datos
/// personales enmascara el número de cuenta y el nombre (2 letras + <c>***</c>) y el correo (<c>xx***@dominio</c>).
/// Es lo que MVC registra en el evento 102 (Trace) con los argumentos de la acción.
/// </summary>
public sealed class ContratosEnmascaradosTests
{
    private const string Cuenta = "QA-20261234";
    private const string Nombre = "María Fernanda López";
    private const string Correo = "maria.lopez@qa.aulacheck.test";
    private const string CuentaMascara = "QA***";
    private const string NombreMascara = "Ma***";
    private const string CorreoMascara = "ma***@qa.aulacheck.test";

    private static readonly DateTime Fecha = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);

    private static void AssertSinDatosEnClaro(string texto)
    {
        Assert.DoesNotContain(Cuenta, texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("20261234", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Nombre, texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Fernanda", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("López", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Correo, texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("maria.lopez", texto, StringComparison.OrdinalIgnoreCase);
    }

    public static TheoryData<string, object, string[]> Records() => new()
    {
        {
            "EstudianteRequest",
            new EstudianteRequest { NumeroCuenta = Cuenta, NombreCompleto = Nombre, EmailInstitucional = Correo },
            ["NumeroCuenta = " + CuentaMascara, "NombreCompleto = " + NombreMascara, "EmailInstitucional = " + CorreoMascara]
        },
        {
            "EstudianteResponse",
            new EstudianteResponse(7, Cuenta, Nombre, Correo, true, 42),
            ["Id = 7", "NumeroCuenta = " + CuentaMascara, "NombreCompleto = " + NombreMascara, "EmailInstitucional = " + CorreoMascara, "Activo = True", "UsuarioId = 42"]
        },
        {
            "MatriculaResponse",
            new MatriculaResponse(3, 7, Cuenta, Nombre, Correo, "Activa", Fecha),
            ["AsignaturaId = 3", "EstudianteId = 7", "NumeroCuenta = " + CuentaMascara, "NombreCompleto = " + NombreMascara, "EmailInstitucional = " + CorreoMascara, "Estado = Activa"]
        },
        {
            "MeEstudianteResponse",
            new MeEstudianteResponse(7, Cuenta, Correo),
            ["NumeroCuenta = " + CuentaMascara, "EmailInstitucional = " + CorreoMascara]
        },
        {
            "DocenteResponse",
            new DocenteResponse(1, 2, "D-01", Nombre, Correo, "Informática"),
            ["CodigoEmpleado = D-01", "NombreCompleto = " + NombreMascara, "Email = " + CorreoMascara, "Departamento = Informática"]
        },
        {
            "DocenteResumenResponse",
            new DocenteResumenResponse(1, Nombre, "D-01"),
            ["NombreCompleto = " + NombreMascara, "CodigoEmpleado = D-01"]
        },
        {
            "UsuarioResponse",
            new UsuarioResponse(5, Correo, Nombre, "Estudiante", true, null),
            ["Email = " + CorreoMascara, "NombreCompleto = " + NombreMascara, "Rol = Estudiante", "UltimoAccesoUtc = null"]
        },
        {
            "LoginUserResponse",
            new LoginUserResponse(5, Correo, Nombre, "Estudiante"),
            ["Email = " + CorreoMascara, "NombreCompleto = " + NombreMascara, "Rol = Estudiante"]
        },
        {
            "MeResponse",
            new MeResponse(5, Correo, Nombre, "Estudiante", true, Fecha, null, new MeEstudianteResponse(7, Cuenta, Correo)),
            ["Email = " + CorreoMascara, "NombreCompleto = " + NombreMascara, "Docente = null", "NumeroCuenta = " + CuentaMascara]
        },
        {
            // Registros que CONTIENEN a los anteriores: el enmascarado se propaga.
            "AsignaturaResponse (contiene DocenteResumenResponse)",
            new AsignaturaResponse(3, "PM1", "Programación", "A", "2026-III", true, new DocenteResumenResponse(1, Nombre, "D-01"), 4),
            ["Codigo = PM1", "NombreCompleto = " + NombreMascara]
        },
        {
            "LoginResponse (contiene LoginUserResponse)",
            new LoginResponse("eyJ.token.firma", "Bearer", Fecha, 3600, new LoginUserResponse(5, Correo, Nombre, "Estudiante")),
            ["AccessToken = ***", "Email = " + CorreoMascara, "NombreCompleto = " + NombreMascara]
        },
    };

    [Theory]
    [MemberData(nameof(Records))]
    public void ToString_EnmascaraDatosPersonales(string tipo, object record, string[] esperados)
    {
        var texto = record.ToString()!;

        Assert.StartsWith(tipo.Split(' ')[0] + " {", texto, StringComparison.Ordinal);
        AssertSinDatosEnClaro(texto);
        Assert.All(esperados, e => Assert.Contains(e, texto, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ab", "x@y.test", "***", "x***@y.test")]
    [InlineData("  QA-1  ", "  Mixto.CASE@QA.Test ", "QA***", "mi***@qa.test")]
    [InlineData("", "sin-arroba", "***", "***")]
    public void ToString_ValoresCortosOAtipicos(string cuenta, string correo, string cuentaEsperada, string correoEsperado)
    {
        var texto = new EstudianteRequest { NumeroCuenta = cuenta, NombreCompleto = cuenta, EmailInstitucional = correo }.ToString();

        Assert.Contains("NumeroCuenta = " + cuentaEsperada, texto, StringComparison.Ordinal);
        Assert.Contains("EmailInstitucional = " + correoEsperado, texto, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_ConValoresNulos_NoFalla()
    {
        var texto = new EstudianteRequest().ToString();

        Assert.Contains("NumeroCuenta = ***", texto, StringComparison.Ordinal);
        Assert.Contains("EmailInstitucional = ***", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Igualdad_NoSeAfectaPorPrintMembers()
    {
        Assert.Equal(new EstudianteResponse(1, Cuenta, Nombre, Correo, true, null), new EstudianteResponse(1, Cuenta, Nombre, Correo, true, null));
        Assert.NotEqual(new EstudianteResponse(1, Cuenta, Nombre, Correo, true, null), new EstudianteResponse(1, Cuenta + "9", Nombre, Correo, true, null));
        Assert.Equal(
            new EstudianteRequest { NumeroCuenta = Cuenta, NombreCompleto = Nombre, EmailInstitucional = Correo },
            new EstudianteRequest { NumeroCuenta = Cuenta, NombreCompleto = Nombre, EmailInstitucional = Correo });
    }
}
