using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Integraciones;
using static AulaCheck.UnitTests.Integraciones.Canvas;

namespace AulaCheck.UnitTests.Integraciones;

/// <summary>Fase 5: <see cref="ValidadorInstantanea"/> (puro). Cada código de aborto de la regla 6 y de las precisiones.</summary>
public sealed class ValidadorInstantaneaTests
{
    private static InstantaneaCanvas Valida(
        IEnumerable<CursoExterno>? cursos = null,
        IEnumerable<EstudianteExterno>? estudiantes = null,
        IEnumerable<InscripcionExterna>? inscripciones = null)
        => Instantanea(
            cursos ?? [Curso("C-1")],
            estudiantes ?? [Est("U-1", "CTA-1", "u1@x.test"), Est("U-2", "CTA-2", "u2@x.test")],
            inscripciones ?? [Ins("I-1", "C-1", "U-1"), Ins("I-2", "C-1", "U-2", activa: false)]);

    private static IReadOnlyList<IncidenciaSincronizacion> Validar(InstantaneaCanvas? i, string periodo = Periodo)
        => ValidadorInstantanea.Validar(i, periodo, Proveedor);

    private static IncidenciaSincronizacion Unico(IReadOnlyList<IncidenciaSincronizacion> errores, string codigo)
    {
        Assert.True(errores.Count == 1, "Errores: " + string.Join("; ", errores.Select(e => $"{e.Codigo}/{e.Entidad}/{e.IdExterno}")));
        Assert.Equal(codigo, errores[0].Codigo);
        return errores[0];
    }

    [Fact]
    public void InstantaneaValida_SinErrores() => Assert.Empty(Validar(Valida()));

    [Fact]
    public void PeriodoSinDistinguirMayusculasNiEspacios_Valida()
        => Assert.Empty(ValidadorInstantanea.Validar(Valida() with { Periodo = " 2026-iii " }, Periodo, Proveedor));

    [Fact]
    public void Nula_InstantaneaInvalida()
    {
        var e = Unico(Validar(null), CodigosSincronizacion.InstantaneaInvalida);
        Assert.Equal(EntidadesSincronizacion.Instantanea, e.Entidad);
    }

    [Fact]
    public void ListasNulas_InstantaneaInvalida()
    {
        Unico(Validar(Valida() with { Cursos = null! }), CodigosSincronizacion.InstantaneaInvalida);
        Unico(Validar(Valida() with { Estudiantes = null! }), CodigosSincronizacion.InstantaneaInvalida);
        Unico(Validar(Valida() with { Inscripciones = null! }), CodigosSincronizacion.InstantaneaInvalida);
        Unico(Validar(Valida() with { Totales = null! }), CodigosSincronizacion.InstantaneaInvalida);
    }

    [Theory]
    [InlineData("OtroProveedor")]
    [InlineData("canvassimulator")]
    [InlineData("")]
    public void OtroProveedor_InstantaneaInvalida(string proveedor)
        => Unico(Validar(Valida() with { Proveedor = proveedor }), CodigosSincronizacion.InstantaneaInvalida);

    [Fact]
    public void Incompleta_InstantaneaIncompleta()
    {
        var e = Unico(Validar(Valida() with { Completa = false }), CodigosSincronizacion.InstantaneaIncompleta);
        Assert.Equal(EntidadesSincronizacion.Instantanea, e.Entidad);
        Assert.Null(e.IdExterno);
    }

    [Fact]
    public void PeriodoDistinto_PeriodoNoCoincide()
    {
        var e = Unico(Validar(Valida() with { Periodo = "2026-II" }), CodigosSincronizacion.PeriodoNoCoincide);
        Assert.Equal(EntidadesSincronizacion.Instantanea, e.Entidad);
    }

    [Fact]
    public void CursoConPeriodoDistinto_PeriodoNoCoincideEnElCurso()
    {
        var e = Unico(Validar(Valida(cursos: [Curso("C-1", periodo: "2026-II")])), CodigosSincronizacion.PeriodoNoCoincide);
        Assert.Equal(EntidadesSincronizacion.Curso, e.Entidad);
        Assert.Equal("C-1", e.IdExterno);
    }

    [Theory]
    [InlineData(2, 2, 2)]
    [InlineData(1, 3, 2)]
    [InlineData(1, 2, 3)]
    [InlineData(1, 2, 1)]
    [InlineData(0, 2, 2)]
    public void TotalesDistintos_TotalesNoCoinciden(int cursos, int estudiantes, int inscripciones)
        => Unico(Validar(Valida() with { Totales = new TotalesDeclarados(cursos, estudiantes, inscripciones) }), CodigosSincronizacion.TotalesNoCoinciden);

    [Fact]
    public void SinCursos_SinCursos_AunqueLosTotalesCoincidan()
    {
        var e = Unico(Validar(Instantanea([], [], [])), CodigosSincronizacion.SinCursos);
        Assert.Equal(EntidadesSincronizacion.Instantanea, e.Entidad);
    }

    [Fact]
    public void IdDeCursoDuplicado_SinDistinguirMayusculas()
    {
        var errores = Validar(Valida(cursos: [Curso("C-1"), Curso("c-1", codigo: "OTRO")]));
        var e = Unico(errores, CodigosSincronizacion.IdExternoDuplicado);
        Assert.Equal(EntidadesSincronizacion.Curso, e.Entidad);
    }

    [Fact]
    public void IdDeEstudianteDuplicado()
    {
        var e = Unico(Validar(Valida(estudiantes: [Est("U-1", "CTA-1", "u1@x.test"), Est("U-2", "CTA-2", "u2@x.test"), Est(" U-2 ", "CTA-3", "u3@x.test")])),
            CodigosSincronizacion.IdExternoDuplicado);
        Assert.Equal(EntidadesSincronizacion.Estudiante, e.Entidad);
        Assert.Equal("U-2", e.IdExterno);
    }

    [Fact]
    public void IdDeInscripcionDuplicado()
    {
        var e = Unico(Validar(Valida(inscripciones: [Ins("I-1", "C-1", "U-1"), Ins("I-1", "C-1", "U-2")])), CodigosSincronizacion.IdExternoDuplicado);
        Assert.Equal(EntidadesSincronizacion.Inscripcion, e.Entidad);
    }

    [Fact]
    public void ClaveNaturalDeCursoDuplicada()
    {
        var e = Unico(Validar(Valida(cursos: [Curso("C-1", codigo: "IS1"), Curso("C-2", codigo: " is1 ", seccion: "a")])), CodigosSincronizacion.ClaveDuplicada);
        Assert.Equal("C-2", e.IdExterno);
    }

    [Theory]
    [InlineData("CTA-1", "otro@x.test")]
    [InlineData("cta-1", "otro@x.test")]
    [InlineData("CTA-9", " U1@X.TEST ")]
    public void CuentaOCorreoDuplicado_ClaveDuplicada_SinDatosPersonalesEnElDetalle(string cuenta, string email)
    {
        var e = Unico(Validar(Valida(estudiantes: [Est("U-1", "CTA-1", "u1@x.test"), Est("U-2", "CTA-2", "u2@x.test"), Est("U-3", cuenta, email)])),
            CodigosSincronizacion.ClaveDuplicada);
        Assert.Equal("U-3", e.IdExterno);
        Assert.DoesNotContain("@", e.Detalle, StringComparison.Ordinal);
        Assert.DoesNotContain("CTA", e.Detalle, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParCursoEstudianteDuplicado_ClaveDuplicada()
        => Unico(Validar(Valida(inscripciones: [Ins("I-1", "C-1", "U-1"), Ins("I-2", "c-1", "u-1", activa: false)])), CodigosSincronizacion.ClaveDuplicada);

    [Fact]
    public void InscripcionACursoInexistente_ReferenciaInexistente()
    {
        var e = Unico(Validar(Valida(inscripciones: [Ins("I-1", "C-1", "U-1"), Ins("I-2", "C-404", "U-2")])), CodigosSincronizacion.ReferenciaInexistente);
        Assert.Equal("I-2", e.IdExterno);
        Assert.Contains("curso", e.Detalle, StringComparison.Ordinal);
    }

    [Fact]
    public void InscripcionAEstudianteInexistente_ReferenciaInexistente()
    {
        var e = Unico(Validar(Valida(inscripciones: [Ins("I-1", "C-1", "U-1"), Ins("I-2", "C-1", "U-3999")])), CodigosSincronizacion.ReferenciaInexistente);
        Assert.Contains("estudiante", e.Detalle, StringComparison.Ordinal);
    }

    public static TheoryData<string, CursoExterno> CursosInvalidos() => new()
    {
        { "id vacío", Curso(" ") },
        { "id de 101", Curso(new string('X', 101)) },
        { "código de 21", Curso("C-1", codigo: new string('C', 21)) },
        { "código vacío", Curso("C-1", codigo: "") },
        { "nombre de 151", Curso("C-1", nombre: new string('N', 151)) },
        { "sección de 11", Curso("C-1", seccion: new string('S', 11)) },
        { "periodo de 21", Curso("C-1", periodo: new string('P', 21)) },
        { "correo sin arroba", Curso("C-1", docente: "docente.x.test") },
        { "correo que termina en arroba", Curso("C-1", docente: "docente@") },
        { "correo que empieza en arroba", Curso("C-1", docente: "@x.test") },
        { "correo de 257", Curso("C-1", docente: new string('d', 250) + "@x.test") },
    };

    [Theory]
    [MemberData(nameof(CursosInvalidos))]
    public void CursoConDatosInvalidos_DatosInvalidos(string caso, CursoExterno curso)
    {
        var errores = Validar(Instantanea([curso]));
        Assert.True(errores.Any(e => e.Codigo == CodigosSincronizacion.DatosInvalidos), caso);
        Assert.All(errores, e => Assert.DoesNotContain("@", e.Detalle, StringComparison.Ordinal));
    }

    [Fact]
    public void LimitesExactos_SonValidos()
    {
        var curso = Curso(new string('X', 100), codigo: new string('C', 20), nombre: new string('N', 150), seccion: new string('S', 10),
            docente: new string('d', 249) + "@x.test");
        Assert.Equal(256, curso.EmailDocente.Length);
        var est = Est(new string('U', 100), new string('9', 20), new string('e', 249) + "@x.test", new string('N', 150));
        Assert.Empty(Validar(Instantanea([curso], [est], [Ins(new string('I', 100), curso.IdExterno, est.IdExterno)])));
    }

    [Theory]
    [InlineData("", "a@x.test", "Nombre")]
    [InlineData("123456789012345678901", "a@x.test", "Nombre")]
    [InlineData("CTA", "sin-arroba", "Nombre")]
    [InlineData("CTA", "a@x.test", "")]
    public void EstudianteConDatosInvalidos_DatosInvalidos_SinValoresEnElDetalle(string cuenta, string email, string nombre)
    {
        var errores = Validar(Instantanea([Curso("C-1")], [new EstudianteExterno("U-1", cuenta, nombre, email)]));
        var e = Unico(errores, CodigosSincronizacion.DatosInvalidos);
        Assert.Equal("U-1", e.IdExterno);
        if (cuenta.Length > 0)
        {
            Assert.DoesNotContain(cuenta, e.Detalle, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void InscripcionSinId_DatosInvalidos()
        => Unico(Validar(Valida(inscripciones: [Ins("I-1", "C-1", "U-1"), Ins("", "C-1", "U-2")])), CodigosSincronizacion.DatosInvalidos);

    [Fact]
    public void VariosDefectos_SeInformanTodos()
    {
        var codigos = Validar(Valida() with { Completa = false, Periodo = "2026-II", Totales = new TotalesDeclarados(9, 9, 9) }).Select(e => e.Codigo).ToList();
        Assert.Contains(CodigosSincronizacion.InstantaneaIncompleta, codigos);
        Assert.Contains(CodigosSincronizacion.PeriodoNoCoincide, codigos);
        Assert.Contains(CodigosSincronizacion.TotalesNoCoinciden, codigos);
    }

    [Fact]
    public void MasDeCienErrores_SeResumenEnUnaSolaEntradaFinal()
    {
        var cursos = Enumerable.Range(1, 150).Select(i => Curso($"C-{i}", codigo: new string('C', 21))).ToList();
        var errores = Validar(Instantanea(cursos));
        Assert.Equal(ValidadorInstantanea.MaximoErrores + 1, errores.Count);
        Assert.Equal("Hay 50 errores más que no se muestran.", errores[^1].Detalle);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("incompleto", CodigosSincronizacion.InstantaneaIncompleta)]
    [InlineData("totales-incorrectos", CodigosSincronizacion.TotalesNoCoinciden)]
    [InlineData("periodo-distinto", CodigosSincronizacion.PeriodoNoCoincide)]
    [InlineData("sin-cursos", CodigosSincronizacion.SinCursos)]
    [InlineData("ids-duplicados", CodigosSincronizacion.IdExternoDuplicado)]
    [InlineData("referencia-inexistente", CodigosSincronizacion.ReferenciaInexistente)]
    [InlineData("conflicto-identidad", "")] // D5-1 corregido: ya no repite claves dentro de la instantánea
    [InlineData("retiro-masivo", "")]
    public async Task EscenariosDelSimulador(string? escenario, string codigo)
    {
        var instantanea = escenario is null ? await LeerSimuladorAsync() : await LeerSimuladorAsync(Escenario(escenario));
        var errores = Validar(instantanea);
        if (codigo.Length == 0)
        {
            Assert.Empty(errores);
        }
        else
        {
            Assert.Contains(errores, e => e.Codigo == codigo);
            Assert.All(errores, e => Assert.DoesNotContain("@", e.Detalle, StringComparison.Ordinal));
        }
    }
}
