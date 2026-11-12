using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Integrations.Canvas;
using AulaCheck.Pruebas.Compartido;
using static AulaCheck.UnitTests.Integraciones.Canvas;

namespace AulaCheck.UnitTests.Integraciones;

/// <summary>
/// Fase 5: <see cref="SimulatedCanvasProvider"/> (SIMULADOR; datos ficticios). Lectura del periodo por defecto y de
/// los escenarios, errores de formato y navegación de rutas. Los datos temporales se escriben DENTRO de la carpeta de
/// salida de las pruebas (en el proyecto) y se borran al terminar.
/// </summary>
public sealed class SimulatedCanvasProviderTests
{
    private static SimulatedCanvasProvider Proveedor(string ruta = CanvasSimulatorOptions.RutaDatosPorDefecto)
        => new(new CanvasSimulatorOptions { RutaDatos = ruta }, AppContext.BaseDirectory);

    private static void SinRutasNiDatos(string mensaje)
    {
        Assert.DoesNotContain(":\\", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain(":/", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("Proyectos", mensaje, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("simulators", mensaje, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("DEMO-", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain(AppContext.BaseDirectory, mensaje, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NombreDelProveedor_CanvasSimulator()
        => Assert.Equal("CanvasSimulator", Proveedor().Proveedor);

    [Fact]
    public async Task Periodo2026III_SeLeeCompleto()
    {
        var i = await Proveedor().ObtenerInstantaneaAsync("2026-III", CancellationToken.None);
        Assert.Equal(("CanvasSimulator", "2026-III", true), (i.Proveedor, i.Periodo, i.Completa));
        Assert.Equal(new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc), i.GeneradaEnUtc);
        Assert.Equal(DateTimeKind.Utc, i.GeneradaEnUtc.Kind);
        Assert.Equal(new TotalesDeclarados(5, 15, 36), i.Totales);
        Assert.Equal((5, 15, 36), (i.Cursos.Count, i.Estudiantes.Count, i.Inscripciones.Count));
        Assert.Equal(new CursoExterno("SIM-CANVAS-COURSE-1004", "DEMO-IS1", "[DEMO] Ingeniería de Software I", "DEMO", "2026-III", "docente02@demo.aulacheck.test"),
            i.Cursos.Single(c => c.IdExterno == "SIM-CANVAS-COURSE-1004"));
        Assert.Equal("[DEMO] Jorge A. Martínez Ruiz", i.Estudiantes.Single(e => e.IdExterno == "SIM-CANVAS-USER-2010").NombreCompleto);
        Assert.Equal("DEMO-1005", i.Estudiantes.Single(e => e.IdExterno == "SIM-CANVAS-USER-3005").NumeroCuenta);
        Assert.False(i.Inscripciones.Single(x => x.IdExterno == "SIM-CANVAS-ENR-4032").Activa);
        Assert.Equal(35, i.Inscripciones.Count(x => x.Activa));
        Assert.All(i.Estudiantes, e => Assert.EndsWith("@demo.aulacheck.test", e.EmailInstitucional, StringComparison.Ordinal));
        Assert.All(i.Cursos, c => Assert.Equal("DEMO", c.Seccion));
    }

    [Fact]
    public async Task PeriodoEnMinusculas_NoExisteLaCarpeta_EnWindowsSeLee()
    {
        // En Windows el sistema de archivos no distingue mayúsculas: "2026-iii" encuentra la carpeta, y el periodo lo
        // toma del manifest. El motor compara el periodo sin distinguir mayúsculas.
        var i = await Proveedor().ObtenerInstantaneaAsync("2026-iii", CancellationToken.None);
        Assert.Equal("2026-III", i.Periodo);
    }

    [Theory]
    [InlineData("incompleto", 5, 15, 36)]
    [InlineData("totales-incorrectos", 5, 15, 36)]
    [InlineData("periodo-distinto", 5, 15, 36)]
    [InlineData("sin-cursos", 0, 0, 0)]
    [InlineData("ids-duplicados", 5, 15, 36)]
    [InlineData("referencia-inexistente", 5, 15, 36)]
    [InlineData("conflicto-identidad", 5, 14, 32)]
    [InlineData("retiro-masivo", 5, 15, 35)]
    public async Task Escenarios_SeDevuelvenTalCual_SinReglasDeNegocio(string escenario, int cursos, int estudiantes, int inscripciones)
    {
        var i = await Proveedor(Escenario(escenario)).ObtenerInstantaneaAsync("2026-III", CancellationToken.None);
        Assert.Equal((cursos, estudiantes, inscripciones), (i.Cursos.Count, i.Estudiantes.Count, i.Inscripciones.Count));
        switch (escenario)
        {
            case "incompleto":
                Assert.False(i.Completa);
                break;
            case "totales-incorrectos":
                Assert.Equal(37, i.Totales.Inscripciones);
                break;
            case "periodo-distinto":
                Assert.Equal("2026-II", i.Periodo);
                break;
            case "ids-duplicados":
                Assert.Equal(2, i.Inscripciones.Count(x => x.IdExterno == "SIM-CANVAS-ENR-4035"));
                break;
            case "referencia-inexistente":
                Assert.Equal("SIM-CANVAS-USER-3999", i.Inscripciones.Single(x => x.IdExterno == "SIM-CANVAS-ENR-4036").IdEstudianteExterno);
                break;
            case "retiro-masivo":
                Assert.Equal(10, i.Inscripciones.Count(x => !x.Activa)); // 9 "deleted" + 4032 "inactive"
                Assert.DoesNotContain(i.Inscripciones, x => x.IdExterno == "SIM-CANVAS-ENR-4026");
                break;
        }
    }

    [Fact]
    public async Task JsonInvalido_ProveedorExternoException_ConMensajeGenerico()
    {
        var ex = await Assert.ThrowsAsync<ProveedorExternoException>(() => Proveedor(Escenario("json-invalido")).ObtenerInstantaneaAsync("2026-III", CancellationToken.None));
        Assert.Contains("enrollments.json", ex.Message, StringComparison.Ordinal);
        Assert.Contains("no es un JSON válido", ex.Message, StringComparison.Ordinal);
        Assert.Null(ex.InnerException);
        SinRutasNiDatos(ex.Message);
    }

    [Theory]
    [InlineData(@"..\..\x")]
    [InlineData("../x")]
    [InlineData("..")]
    [InlineData(@"C:\x")]
    [InlineData("C:")]
    [InlineData(@"\\servidor\x")]
    [InlineData("2026-III/../2026-III")]
    [InlineData("2026 III")]
    [InlineData("2026-III.")]
    [InlineData("%2e%2e")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("123456789012345678901")] // 21 caracteres
    [InlineData("2026-ÍII")]
    public async Task PeriodoConNavegacionDeRutas_SeRechaza(string? periodo)
    {
        var ex = await Assert.ThrowsAsync<ProveedorExternoException>(() => Proveedor().ObtenerInstantaneaAsync(periodo!, CancellationToken.None));
        Assert.Contains("periodo solicitado no es válido", ex.Message, StringComparison.Ordinal);
        SinRutasNiDatos(ex.Message);
    }

    [Fact]
    public async Task PeriodoDe20Caracteres_SeAceptaPeroNoTieneDatos()
    {
        var ex = await Assert.ThrowsAsync<ProveedorExternoException>(() => Proveedor().ObtenerInstantaneaAsync("12345678901234567890", CancellationToken.None));
        Assert.Contains("no tiene datos para el periodo", ex.Message, StringComparison.Ordinal);
        SinRutasNiDatos(ex.Message);
    }

    [Theory]
    [InlineData("no/existe/en/el/repo")]
    [InlineData("")]
    public async Task CarpetaDeDatosInexistente_MensajeSinRuta(string ruta)
    {
        var ex = await Assert.ThrowsAsync<ProveedorExternoException>(() => Proveedor(ruta).ObtenerInstantaneaAsync("2026-III", CancellationToken.None));
        Assert.Contains("Integrations:Canvas:RutaDatos", ex.Message, StringComparison.Ordinal);
        SinRutasNiDatos(ex.Message);
    }

    // ------------------------------------------------------------------ Datos temporales (dentro de la salida de pruebas)

    private const string ManifestValido = """{ "simulado": true, "proveedor": "CanvasSimulator", "periodo": "2026-III", "generadoEnUtc": "2026-11-10T12:00:00Z", "completo": true, "totales": { "cursos": 1, "estudiantes": 1, "inscripciones": 1 } }""";
    private const string CursosValidos = """[ { "id": "C-1", "course_code": "X1", "name": "[QA] X", "section": "QA", "term": "2026-III", "teacher_email": "secreto.docente@qa.aulacheck.test" } ]""";
    private const string UsuariosValidos = """[ { "id": "U-1", "sis_user_id": "QA-SECRETO-1", "name": "[QA] Persona", "login_id": "login.secreto@qa.aulacheck.test", "email": "secreto@qa.aulacheck.test" } ]""";
    private const string InscripcionesValidas = """[ { "id": "E-1", "course_id": "C-1", "user_id": "U-1", "enrollment_state": "deleted", "type": "StudentEnrollment", "extra": 1 } ]""";

    private static async Task<T> ConDatosAsync<T>(Func<string, Task<T>> prueba, string? manifest = ManifestValido, string? cursos = CursosValidos,
        string? usuarios = UsuariosValidos, string? inscripciones = InscripcionesValidas)
    {
        var raiz = CarpetaTemporalQa.Crear();
        var carpeta = Path.Combine(raiz, "2026-III");
        Directory.CreateDirectory(carpeta);
        try
        {
            void Escribir(string archivo, string? contenido)
            {
                if (contenido is not null)
                {
                    File.WriteAllText(Path.Combine(carpeta, archivo), contenido);
                }
            }

            Escribir("manifest.json", manifest);
            Escribir("courses.json", cursos);
            Escribir("users.json", usuarios);
            Escribir("enrollments.json", inscripciones);
            return await prueba(raiz);
        }
        finally
        {
            CarpetaTemporalQa.Borrar(raiz);
        }
    }

    private static Task<ProveedorExternoException> FallaAsync(string? manifest = ManifestValido, string? cursos = CursosValidos, string? usuarios = UsuariosValidos, string? inscripciones = InscripcionesValidas)
        => ConDatosAsync(
            raiz => Assert.ThrowsAsync<ProveedorExternoException>(() => Proveedor(raiz).ObtenerInstantaneaAsync("2026-III", CancellationToken.None)),
            manifest, cursos, usuarios, inscripciones);

    [Fact]
    public async Task RutaAbsoluta_DatosValidos_MapeoAlPuertoNeutral()
    {
        var i = await ConDatosAsync(raiz => Proveedor(raiz).ObtenerInstantaneaAsync("2026-III", CancellationToken.None));
        Assert.Equal(new EstudianteExterno("U-1", "QA-SECRETO-1", "[QA] Persona", "secreto@qa.aulacheck.test"), Assert.Single(i.Estudiantes));
        Assert.Equal(new InscripcionExterna("E-1", "C-1", "U-1", false), Assert.Single(i.Inscripciones));
    }

    [Fact]
    public async Task SinEmail_UsaLoginId()
    {
        var usuarios = """[ { "id": "U-1", "sis_user_id": "QA-1", "name": "[QA] P", "login_id": "login@qa.aulacheck.test", "email": "  " } ]""";
        var i = await ConDatosAsync(raiz => Proveedor(raiz).ObtenerInstantaneaAsync("2026-III", CancellationToken.None), usuarios: usuarios);
        Assert.Equal("login@qa.aulacheck.test", Assert.Single(i.Estudiantes).EmailInstitucional);
    }

    [Fact]
    public async Task ToStringDeLosRecords_NoMuestraCorreosNiCuentas()
    {
        var i = await ConDatosAsync(raiz => Proveedor(raiz).ObtenerInstantaneaAsync("2026-III", CancellationToken.None));
        var texto = i.Cursos[0] + " " + i.Estudiantes[0];
        Assert.DoesNotContain("@", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRETO", texto, StringComparison.Ordinal);
    }

    public static TheoryData<string, string?, string?, string?, string?, string> Defectuosos() => new()
    {
        { "falta el manifest", null, CursosValidos, UsuariosValidos, InscripcionesValidas, "Falta el archivo 'manifest.json'" },
        { "falta users", ManifestValido, CursosValidos, null, InscripcionesValidas, "Falta el archivo 'users.json'" },
        { "manifest no simulado", ManifestValido.Replace("\"simulado\": true", "\"simulado\": false", StringComparison.Ordinal), CursosValidos, UsuariosValidos, InscripcionesValidas, "no declara datos simulados" },
        { "otro proveedor", ManifestValido.Replace("\"CanvasSimulator\"", "\"Canvas\"", StringComparison.Ordinal), CursosValidos, UsuariosValidos, InscripcionesValidas, "no declara datos simulados" },
        { "sin completo", ManifestValido.Replace("\"completo\": true,", string.Empty, StringComparison.Ordinal), CursosValidos, UsuariosValidos, InscripcionesValidas, "'completo'" },
        { "fecha inválida", ManifestValido.Replace("2026-11-10T12:00:00Z", "ayer", StringComparison.Ordinal), CursosValidos, UsuariosValidos, InscripcionesValidas, "generadoEnUtc" },
        { "estado desconocido", ManifestValido, CursosValidos, UsuariosValidos, InscripcionesValidas.Replace("deleted", "completed", StringComparison.Ordinal), "enrollment_state" },
        { "falta el correo del docente", ManifestValido, CursosValidos.Replace("\"teacher_email\"", "\"x\"", StringComparison.Ordinal), UsuariosValidos, InscripcionesValidas, "'teacher_email'" },
        { "sin email ni login", ManifestValido, CursosValidos, UsuariosValidos.Replace("\"login_id\"", "\"a\"", StringComparison.Ordinal).Replace("\"email\"", "\"b\"", StringComparison.Ordinal), InscripcionesValidas, "'email'" },
        { "elemento null", ManifestValido, CursosValidos, "[ null ]", InscripcionesValidas, "es null" },
        { "archivo null", ManifestValido, "null", UsuariosValidos, InscripcionesValidas, "vacío o es null" },
        { "tipo incorrecto con correo", ManifestValido, CursosValidos, """[ { "id": 5, "sis_user_id": "QA-SECRETO-2", "email": "otro.secreto@qa.aulacheck.test" } ]""", InscripcionesValidas, "no es un JSON válido" },
        { "comentarios", ManifestValido, "// secreto@qa.aulacheck.test\n" + CursosValidos, UsuariosValidos, InscripcionesValidas, "no es un JSON válido" },
        { "coma final", ManifestValido, CursosValidos.TrimEnd(']') + ",]", UsuariosValidos, InscripcionesValidas, "no es un JSON válido" },
        { "objeto en lugar de arreglo", ManifestValido, "{}", UsuariosValidos, InscripcionesValidas, "no es un JSON válido" },
    };

    [Theory]
    [MemberData(nameof(Defectuosos))]
    public async Task DatosDefectuosos_ProveedorExternoException_SinRutasNiDatosPersonales(string caso, string? manifest, string? cursos, string? usuarios, string? inscripciones, string fragmento)
    {
        var ex = await FallaAsync(manifest, cursos, usuarios, inscripciones);
        Assert.True(ex.Message.Contains(fragmento, StringComparison.Ordinal), $"{caso}: {ex.Message}");
        Assert.DoesNotContain("SECRETO", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(ex.InnerException);
        SinRutasNiDatos(ex.Message);
    }

    [Fact]
    public async Task ArchivoBloqueado_ErrorDeLectura_SinRuta()
    {
        var ex = await ConDatosAsync(async raiz =>
        {
            await using var bloqueo = new FileStream(Path.Combine(raiz, "2026-III", "users.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return await Assert.ThrowsAsync<ProveedorExternoException>(() => Proveedor(raiz).ObtenerInstantaneaAsync("2026-III", CancellationToken.None));
        });
        Assert.Contains("No se pudo leer el archivo 'users.json'", ex.Message, StringComparison.Ordinal);
        SinRutasNiDatos(ex.Message);
    }

    [Fact]
    public async Task Cancelacion_SePropaga()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Proveedor().ObtenerInstantaneaAsync("2026-III", cts.Token));
    }
}
