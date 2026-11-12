using System.Globalization;
using System.Net;
using System.Text.Json;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.IntegrationTests.Soporte;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// End to end contra AulaCheckDB: login de los 3 tipos de usuario demo (SIEMPRE con la contraseña correcta),
/// /me, endpoints de verificación con datos reales, bloqueo e inactividad con usuarios temporales [QA].
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class AulaCheckDbE2ETests(AulaCheckDbE2EFixture fixture)
{
    private const string Admin = "admin@demo.aulacheck.test";
    private const string Docente = "docente01@demo.aulacheck.test";
    private const string Estudiante = "estudiante01@demo.aulacheck.test";

    private HttpClient Cliente() => fixture.Factory.CreateClient();

    [Theory]
    [InlineData(Admin, "Administrador")]
    [InlineData(Docente, "Docente")]
    [InlineData(Estudiante, "Estudiante")]
    public async Task Login_UsuariosDemo_200(string email, string rol)
    {
        using var client = Cliente();
        var antes = DateTime.UtcNow.AddSeconds(-2);

        using var response = await Http.LoginAsync(client, email, DemoDataSeeder.DemoPassword);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Bearer", json.GetProperty("tokenType").GetString());
        Assert.Equal(email, json.GetProperty("user").GetProperty("email").GetString());
        Assert.Equal(rol, json.GetProperty("user").GetProperty("rol").GetString());
        Assert.StartsWith("[DEMO] ", json.GetProperty("user").GetProperty("nombreCompleto").GetString(), StringComparison.Ordinal);

        // El login exitoso actualizó UltimoAccesoUtc y dejó el contador en 0.
        var fila = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT UltimoAccesoUtc, IntentosFallidosConsecutivos, BloqueadoHastaUtc FROM seguridad.Usuarios WHERE Email = @e", ("@e", email)));
        Assert.True((DateTime)fila["UltimoAccesoUtc"]! >= antes);
        Assert.Equal(0, fila["IntentosFallidosConsecutivos"]);
        Assert.Null(fila["BloqueadoHastaUtc"]);
    }

    [Fact]
    public async Task Me_Docente_DevuelveSuFichaDeDocente()
    {
        using var client = Cliente();
        var token = await Http.TokenAsync(client, Docente, DemoDataSeeder.DemoPassword);

        using var response = await Http.GetAsync(client, "/api/auth/me", token);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var esperado = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT d.Id, d.CodigoEmpleado, d.Departamento, u.Id AS UsuarioId FROM academico.Docentes d JOIN seguridad.Usuarios u ON u.Id = d.UsuarioId WHERE u.Email = @e",
            ("@e", Docente)));
        Assert.Equal((int)esperado["UsuarioId"]!, json.GetProperty("id").GetInt32());
        Assert.Equal("Docente", json.GetProperty("rol").GetString());
        Assert.True(json.GetProperty("activo").GetBoolean());
        Assert.EndsWith("Z", json.GetProperty("ultimoAccesoUtc").GetString(), StringComparison.Ordinal);
        var docente = json.GetProperty("docente");
        Assert.Equal((int)esperado["Id"]!, docente.GetProperty("id").GetInt32());
        Assert.Equal("DEMO-D01", docente.GetProperty("codigoEmpleado").GetString());
        Assert.Equal((string?)esperado["Departamento"], docente.GetProperty("departamento").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("estudiante").ValueKind);

        // El token lleva docente_id = Id de la ficha.
        Assert.Equal(((int)esperado["Id"]!).ToString(CultureInfo.InvariantCulture), TokensDePrueba.LeerPayload(token).GetProperty("docente_id").GetString());
    }

    [Fact]
    public async Task Me_Estudiante_DevuelveSuFichaDeEstudiante()
    {
        using var client = Cliente();
        var token = await Http.TokenAsync(client, Estudiante, DemoDataSeeder.DemoPassword);

        using var response = await Http.GetAsync(client, "/api/auth/me", token);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var esperado = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT e.Id, e.NumeroCuenta, e.EmailInstitucional FROM academico.Estudiantes e JOIN seguridad.Usuarios u ON u.Id = e.UsuarioId WHERE u.Email = @e",
            ("@e", Estudiante)));
        Assert.Equal("Estudiante", json.GetProperty("rol").GetString());
        var estudiante = json.GetProperty("estudiante");
        Assert.Equal((int)esperado["Id"]!, estudiante.GetProperty("id").GetInt32());
        Assert.Equal("DEMO-0001", estudiante.GetProperty("numeroCuenta").GetString());
        Assert.Equal((string)esperado["EmailInstitucional"]!, estudiante.GetProperty("emailInstitucional").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("docente").ValueKind);
        Assert.Equal(((int)esperado["Id"]!).ToString(CultureInfo.InvariantCulture), TokensDePrueba.LeerPayload(token).GetProperty("estudiante_id").GetString());
    }

    [Fact]
    public async Task Me_Administrador_SinFichas()
    {
        using var client = Cliente();
        var token = await Http.TokenAsync(client, Admin, DemoDataSeeder.DemoPassword);

        using var response = await Http.GetAsync(client, "/api/auth/me", token);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Administrador", json.GetProperty("rol").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("docente").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("estudiante").ValueKind);
        var payload = TokensDePrueba.LeerPayload(token);
        Assert.False(payload.TryGetProperty("docente_id", out _));
        Assert.False(payload.TryGetProperty("estudiante_id", out _));
    }

    [Fact]
    public async Task Docente_MisAsignaturas_CoincidenConLaBase()
    {
        using var client = Cliente();
        var token = await Http.TokenAsync(client, Docente, DemoDataSeeder.DemoPassword);

        using var response = await Http.GetAsync(client, "/api/docentes/me/asignaturas", token);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var esperadas = await AulaCheckDbE2EFixture.ConsultarAsync(
            """
            SELECT a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo,
                   (SELECT COUNT(*) FROM academico.Matriculas m WHERE m.AsignaturaId = a.Id AND m.Estado = N'Activa') AS Activas
            FROM academico.Asignaturas a
            JOIN academico.Docentes d ON d.Id = a.DocenteId
            JOIN seguridad.Usuarios u ON u.Id = d.UsuarioId
            WHERE u.Email = @e
            ORDER BY a.Periodo, a.Codigo, a.Seccion
            """,
            ("@e", Docente));
        Assert.NotEmpty(esperadas);
        Assert.Equal(
            esperadas.Select(f => $"{f["Id"]}|{f["Codigo"]}|{f["Nombre"]}|{f["Seccion"]}|{f["Periodo"]}|{f["Activas"]}"),
            json.EnumerateArray().Select(a => $"{a.GetProperty("id").GetInt32()}|{a.GetProperty("codigo").GetString()}|{a.GetProperty("nombre").GetString()}|{a.GetProperty("seccion").GetString()}|{a.GetProperty("periodo").GetString()}|{a.GetProperty("estudiantesMatriculados").GetInt32()}"));
    }

    [Fact]
    public async Task Estudiante_MisMatriculas_CoincidenConLaBase()
    {
        using var client = Cliente();
        var token = await Http.TokenAsync(client, Estudiante, DemoDataSeeder.DemoPassword);

        using var response = await Http.GetAsync(client, "/api/estudiantes/me/matriculas", token);
        var json = await Http.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var esperadas = await AulaCheckDbE2EFixture.ConsultarAsync(
            """
            SELECT a.Id, a.Codigo, a.Nombre, a.Seccion, a.Periodo, m.Estado
            FROM academico.Matriculas m
            JOIN academico.Estudiantes e ON e.Id = m.EstudianteId
            JOIN academico.Asignaturas a ON a.Id = m.AsignaturaId
            JOIN seguridad.Usuarios u ON u.Id = e.UsuarioId
            WHERE u.Email = @e
            ORDER BY a.Periodo, a.Codigo, a.Seccion
            """,
            ("@e", Estudiante));
        Assert.NotEmpty(esperadas);
        Assert.Equal(
            esperadas.Select(f => $"{f["Id"]}|{f["Codigo"]}|{f["Nombre"]}|{f["Seccion"]}|{f["Periodo"]}|{f["Estado"]}"),
            json.EnumerateArray().Select(m => $"{m.GetProperty("asignaturaId").GetInt32()}|{m.GetProperty("codigo").GetString()}|{m.GetProperty("nombre").GetString()}|{m.GetProperty("seccion").GetString()}|{m.GetProperty("periodo").GetString()}|{m.GetProperty("estado").GetString()}"));
    }

    [Fact]
    public async Task Admin_Usuarios_ListaRealSinPasswordHash()
    {
        using var client = Cliente();
        var token = await Http.TokenAsync(client, Admin, DemoDataSeeder.DemoPassword);

        using var response = await Http.GetAsync(client, "/api/usuarios", token);
        var texto = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("passwordHash", texto, StringComparison.OrdinalIgnoreCase);
        var hashes = await AulaCheckDbE2EFixture.ConsultarAsync("SELECT PasswordHash FROM seguridad.Usuarios");
        Assert.All(hashes, h => Assert.DoesNotContain((string)h["PasswordHash"]!, texto, StringComparison.Ordinal));

        var esperados = await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id, Email, Rol, Activo FROM seguridad.Usuarios ORDER BY Id");
        using var doc = JsonDocument.Parse(texto);
        var lista = doc.RootElement.EnumerateArray().ToList();
        Assert.Equal(11, lista.Count);
        Assert.Equal(
            esperados.Select(f => $"{f["Id"]}|{f["Email"]}|{f["Rol"]}|{f["Activo"]}"),
            lista.Select(u => $"{u.GetProperty("id").GetInt32()}|{u.GetProperty("email").GetString()}|{u.GetProperty("rol").GetString()}|{u.GetProperty("activo").GetBoolean()}"));
        Assert.All(lista, u => Assert.Equal(["activo", "email", "id", "nombreCompleto", "rol", "ultimoAccesoUtc"], Http.Propiedades(u)));
        Assert.Equal(1, lista.Count(u => u.GetProperty("rol").GetString() == "Administrador"));
        Assert.Equal(2, lista.Count(u => u.GetProperty("rol").GetString() == "Docente"));
        Assert.Equal(8, lista.Count(u => u.GetProperty("rol").GetString() == "Estudiante"));
    }

    [Theory]
    [InlineData(Docente, "/api/usuarios")]
    [InlineData(Estudiante, "/api/docentes/me/asignaturas")]
    [InlineData(Admin, "/api/estudiantes/me/matriculas")]
    public async Task OtroRol_403_ConDatosReales(string email, string ruta)
    {
        using var client = Cliente();
        var token = await Http.TokenAsync(client, email, DemoDataSeeder.DemoPassword);

        using var response = await Http.GetAsync(client, ruta, token);

        await Http.AssertProblemAsync(response, HttpStatusCode.Forbidden, Http.DetalleProhibido);
    }

    [Fact]
    public async Task UsuarioTemporal_CincoContrasenasIncorrectas_QuedaBloqueadoEnLaBaseY429()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            using var client = Cliente();
            for (var i = 1; i <= 5; i++)
            {
                using var r = await Http.LoginAsync(client, email, "Qa.Incorrecta-" + i);
                await Http.AssertProblemAsync(r, HttpStatusCode.Unauthorized, Http.DetalleCredenciales);

                var intermedio = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
                    "SELECT IntentosFallidosConsecutivos, BloqueadoHastaUtc FROM seguridad.Usuarios WHERE Id = @id", ("@id", id)));
                if (i < 5)
                {
                    Assert.Equal(i, intermedio["IntentosFallidosConsecutivos"]);
                    Assert.Null(intermedio["BloqueadoHastaUtc"]);
                }
            }

            var fila = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT IntentosFallidosConsecutivos, BloqueadoHastaUtc, SYSUTCDATETIME() AS Ahora FROM seguridad.Usuarios WHERE Id = @id", ("@id", id)));
            Assert.NotNull(fila["BloqueadoHastaUtc"]);
            Assert.Equal(0, fila["IntentosFallidosConsecutivos"]);
            var restante = (DateTime)fila["BloqueadoHastaUtc"]! - (DateTime)fila["Ahora"]!;
            Assert.InRange(restante.TotalMinutes, 14, 15.1);

            using var sexta = await Http.LoginAsync(client, email, "Qa.Incorrecta-6");
            await Http.AssertProblemAsync(sexta, HttpStatusCode.TooManyRequests, Http.DetalleDemasiados);
            Assert.InRange(Http.RetryAfterSegundos(sexta), 840, 900);

            // Bloqueada: ni con la contraseña correcta.
            using var correcta = await Http.LoginAsync(client, email, password);
            await Http.AssertProblemAsync(correcta, HttpStatusCode.TooManyRequests, Http.DetalleDemasiados);

            // Logs: ni las contraseñas usadas ni el correo completo del intento fallido.
            Assert.All(fixture.Factory.Logs.Entradas, e =>
            {
                Assert.DoesNotContain(password, e.TextoCompleto, StringComparison.Ordinal);
                Assert.DoesNotContain("Qa.Incorrecta-", e.TextoCompleto, StringComparison.Ordinal);
                Assert.DoesNotContain(email, e.TextoCompleto, StringComparison.Ordinal);
                Assert.DoesNotContain(DemoDataSeeder.DemoPassword, e.TextoCompleto, StringComparison.Ordinal);
            });
            Assert.Contains(fixture.Factory.Logs.Entradas, e => e.Mensaje.Contains("qa***" + AulaCheckDbE2EFixture.DominioQa, StringComparison.Ordinal));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }

        Assert.Empty(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM seguridad.Usuarios WHERE Id = @id", ("@id", id)));
    }

    [Fact]
    public async Task UsuarioTemporalInactivo_ConContrasenaCorrecta_401()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Docente, activo: false);
        try
        {
            using var client = Cliente();

            using var response = await Http.LoginAsync(client, email, password);

            await Http.AssertProblemAsync(response, HttpStatusCode.Unauthorized, Http.DetalleCredenciales);
            var fila = Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync(
                "SELECT UltimoAccesoUtc, IntentosFallidosConsecutivos FROM seguridad.Usuarios WHERE Id = @id", ("@id", id)));
            Assert.Null(fila["UltimoAccesoUtc"]);
            Assert.Equal(0, fila["IntentosFallidosConsecutivos"]);
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    [Fact]
    public async Task UsuarioTemporalDesactivadoConTokenVigente_Me401()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            using var client = Cliente();
            var token = await Http.TokenAsync(client, email, password);
            using (var antes = await Http.GetAsync(client, "/api/auth/me", token))
            {
                Assert.Equal(HttpStatusCode.OK, antes.StatusCode);
                var json = await Http.JsonAsync(antes);
                Assert.Equal(JsonValueKind.Null, json.GetProperty("estudiante").ValueKind); // sin ficha
            }

            await using (var db = AulaCheckDbE2EFixture.CrearContexto())
            {
                var u = db.Usuarios.Single(x => x.Id == id);
                u.Desactivar();
                await db.SaveChangesAsync();
            }

            using var despues = await Http.GetAsync(client, "/api/auth/me", token);
            await Http.AssertNoAutenticadoAsync(despues);

            // Fase 4 (parte A) sustituye la precisión de la Fase 3 ("los demás endpoints confían en el token hasta su
            // expiración"): un usuario inactivo recibe 401 en TODOS los endpoints protegidos.
            using var matriculas = await Http.GetAsync(client, "/api/estudiantes/me/matriculas", token);
            await Http.AssertNoAutenticadoAsync(matriculas);
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    [Fact]
    public async Task Contrasenas_NingunHashEsLaContrasenaDemoYTodosSonV3()
    {
        var filas = await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Email, PasswordHash FROM seguridad.Usuarios");

        Assert.Equal(11, filas.Count);
        Assert.All(filas, f =>
        {
            var hash = (string)f["PasswordHash"]!;
            Assert.NotEqual(DemoDataSeeder.DemoPassword, hash);
            Assert.DoesNotContain(DemoDataSeeder.DemoPassword, hash, StringComparison.Ordinal);
            var bytes = Convert.FromBase64String(hash);
            Assert.Equal(0x01, bytes[0]); // Identity V3
        });
        Assert.Equal(filas.Count, filas.Select(f => (string)f["PasswordHash"]!).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task NoQuedanUsuariosQa()
    {
        // Las pruebas anteriores de la colección borran sus usuarios en finally; aquí se comprueba el estado actual.
        var restos = await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT Id FROM seguridad.Usuarios WHERE Email LIKE @d OR NombreCompleto LIKE @p",
            ("@d", "%" + AulaCheckDbE2EFixture.DominioQa),
            ("@p", "[[]QA]%"));

        Assert.Empty(restos);
    }
}
