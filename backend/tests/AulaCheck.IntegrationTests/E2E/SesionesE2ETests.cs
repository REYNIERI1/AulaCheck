using System.Net;
using System.Net.Http.Headers;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence.Seed;
using AulaCheck.IntegrationTests.Soporte;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace AulaCheck.IntegrationTests.E2E;

/// <summary>
/// Fase 4 (parte A), end to end contra AulaCheckDB: usuario desactivado, logout, logout-all, reinicio de la API,
/// concurrencia y limpieza de revocaciones vencidas.
/// REGLAS: logout, logout-all y desactivación SOLO con usuarios temporales [QA] (qa-&lt;guid&gt;@qa.aulacheck.test). Con los
/// usuarios demo solo se hacen logins correctos y lecturas. Cada prueba borra en finally primero las filas de
/// TokensRevocados de sus usuarios temporales (FK NO ACTION) y después los usuarios.
/// </summary>
[Collection(ColeccionE2E.Nombre)]
public sealed class SesionesE2ETests(AulaCheckDbE2EFixture fixture, ITestOutputHelper output)
{
    private const int Concurrencia = 16;

    /// <summary>Los seis endpoints protegidos (método y ruta).</summary>
    private static readonly (string Metodo, string Ruta)[] Protegidos =
    [
        ("GET", "/api/auth/me"),
        ("GET", "/api/usuarios"),
        ("GET", "/api/docentes/me/asignaturas"),
        ("GET", "/api/estudiantes/me/matriculas"),
        ("POST", "/api/auth/logout"),
        ("POST", "/api/auth/logout-all"),
    ];

    private static string RutaDelRol(RolUsuario rol) => rol switch
    {
        RolUsuario.Administrador => "/api/usuarios",
        RolUsuario.Docente => "/api/docentes/me/asignaturas",
        _ => "/api/estudiantes/me/matriculas",
    };

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient client, string metodo, string ruta, string token)
    {
        var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> LogoutAsync(HttpClient client, string token) => EnviarAsync(client, "POST", "/api/auth/logout", token);

    private static Task<HttpResponseMessage> LogoutAllAsync(HttpClient client, string token) => EnviarAsync(client, "POST", "/api/auth/logout-all", token);

    private static async Task<HttpStatusCode> CodigoAsync(HttpClient client, string metodo, string ruta, string token)
    {
        using var r = await EnviarAsync(client, metodo, ruta, token);
        return r.StatusCode;
    }

    private static string Jti(string token) => TokensDePrueba.LeerPayload(token).GetProperty("jti").GetString()!;

    private static DateTime Exp(string token)
        => DateTimeOffset.FromUnixTimeSeconds(TokensDePrueba.LeerPayload(token).GetProperty("exp").GetInt64()).UtcDateTime;

    private static async Task<Guid> SelloEnBaseAsync(int id)
        => (Guid)Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT SelloSeguridad FROM seguridad.Usuarios WHERE Id = @id", ("@id", id)))["SelloSeguridad"]!;

    private static Task<List<Dictionary<string, object?>>> RevocadosDeAsync(int id)
        => AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT Jti, UsuarioId, ExpiraEnUtc, RevocadoEnUtc FROM seguridad.TokensRevocados WHERE UsuarioId = @id ORDER BY Id", ("@id", id));

    /// <summary>Logs Warning+ que la API generó durante la última ráfaga de <see cref="SimultaneasAsync"/>.</summary>
    private List<CapturaDeLogs.EntradaLog> UltimosLogsDeRafaga { get; set; } = [];

    /// <summary>Ejecuta <paramref name="n"/> operaciones a la vez (todas esperan la misma señal de salida).</summary>
    /// <remarks>
    /// Escribe en la salida de la prueba los logs de nivel Warning o superior que la API generó mientras tanto
    /// (p. ej. reintentos de EF por interbloqueo) y los deja en <see cref="UltimosLogsDeRafaga"/>.
    /// </remarks>
    private async Task<T[]> SimultaneasAsync<T>(int n, Func<int, Task<T>> operacion)
    {
        var previos = fixture.Factory.Logs.Entradas.Count;
        var salida = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = Enumerable.Range(0, n).Select(i => Task.Run(async () =>
        {
            await salida.Task;
            return await operacion(i);
        })).ToArray();
        salida.SetResult();
        var resultados = await Task.WhenAll(tareas);

        var nuevos = fixture.Factory.Logs.Entradas.Skip(previos).Where(e => e.Nivel >= LogLevel.Warning).ToList();
        output.WriteLine($"Operaciones simultáneas: {n}. Logs Warning+ de la API durante la ráfaga: {nuevos.Count}.");
        foreach (var e in nuevos)
        {
            output.WriteLine($"  [{e.Nivel}] {e.Categoria} ({e.EventoId}): {e.TextoCompleto}");
        }

        UltimosLogsDeRafaga = nuevos;
        return resultados;
    }

    // =====================================================================================================
    // Usuario desactivado
    // =====================================================================================================

    [Theory]
    [InlineData(RolUsuario.Administrador)]
    [InlineData(RolUsuario.Docente)]
    [InlineData(RolUsuario.Estudiante)]
    public async Task UsuarioDesactivadoPorSql_401InmediatoEnTodosLosEndpoints_YAlReactivarElTokenVuelveAServir(RolUsuario rol)
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(rol);
        try
        {
            using var client = fixture.Factory.CreateClient();
            var token = await Http.TokenAsync(client, email, password);
            var sello = await SelloEnBaseAsync(id);
            Assert.Equal(sello.ToString("D"), TokensDePrueba.LeerPayload(token).GetProperty("sst").GetString());
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/auth/me", token));
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", RutaDelRol(rol), token));

            await AulaCheckDbE2EFixture.CambiarActivoQaAsync(id, activo: false);

            // Sin esperar la expiración: la siguiente petición a CADA endpoint protegido responde 401.
            foreach (var (metodo, ruta) in Protegidos)
            {
                using var r = await EnviarAsync(client, metodo, ruta, token);
                await Http.AssertNoAutenticadoAsync(r);
            }

            // Ni logout ni logout-all tuvieron efecto con el usuario inactivo.
            Assert.Empty(await RevocadosDeAsync(id));
            Assert.Equal(sello, await SelloEnBaseAsync(id));

            await AulaCheckDbE2EFixture.CambiarActivoQaAsync(id, activo: true);

            // El sello no cambió: el mismo token vuelve a servir.
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/auth/me", token));
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", RutaDelRol(rol), token));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    // =====================================================================================================
    // Logout
    // =====================================================================================================

    [Fact]
    public async Task Logout_204_RevocaSoloEseToken_UnaFilaConJtiYExpCorrectos()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            using var client = fixture.Factory.CreateClient();
            var a = await Http.TokenAsync(client, email, password);
            var b = await Http.TokenAsync(client, email, password);
            var sello = await SelloEnBaseAsync(id);
            var antes = DateTime.UtcNow.AddSeconds(-5);

            using (var logout = await LogoutAsync(client, a))
            {
                Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
                Assert.Empty(await logout.Content.ReadAsByteArrayAsync());
            }

            var despues = DateTime.UtcNow.AddSeconds(5);

            using (var me = await Http.GetAsync(client, "/api/auth/me", a))
            {
                await Http.AssertNoAutenticadoAsync(me);
            }

            using (var matriculas = await Http.GetAsync(client, "/api/estudiantes/me/matriculas", a))
            {
                await Http.AssertNoAutenticadoAsync(matriculas);
            }

            using (var segundo = await LogoutAsync(client, a))
            {
                await Http.AssertNoAutenticadoAsync(segundo);
            }

            // Otro token del mismo usuario (otro login) sigue sirviendo.
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/auth/me", b));
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/estudiantes/me/matriculas", b));

            var fila = Assert.Single(await RevocadosDeAsync(id));
            Assert.Equal(Jti(a), (string)fila["Jti"]!);
            Assert.Equal(id, (int)fila["UsuarioId"]!);
            Assert.Equal(Exp(a), DateTime.SpecifyKind((DateTime)fila["ExpiraEnUtc"]!, DateTimeKind.Utc));
            Assert.InRange((DateTime)fila["RevocadoEnUtc"]!, antes, despues);
            Assert.Equal(sello, await SelloEnBaseAsync(id)); // logout no rota el sello
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    // =====================================================================================================
    // Logout-all
    // =====================================================================================================

    [Fact]
    public async Task LogoutAll_204_AmbasSesionesDan401_UnLoginNuevoFunciona_YNoAfectaAOtrosUsuarios()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Docente);
        try
        {
            using var client = fixture.Factory.CreateClient();
            var a = await Http.TokenAsync(client, email, password);
            var b = await Http.TokenAsync(client, email, password);
            var demo = await Http.TokenAsync(client, "docente01@demo.aulacheck.test", DemoDataSeeder.DemoPassword); // solo login y lecturas
            var selloAnterior = await SelloEnBaseAsync(id);

            using (var logoutAll = await LogoutAllAsync(client, a))
            {
                Assert.Equal(HttpStatusCode.NoContent, logoutAll.StatusCode);
                Assert.Empty(await logoutAll.Content.ReadAsByteArrayAsync());
            }

            var selloNuevo = await SelloEnBaseAsync(id);
            Assert.NotEqual(selloAnterior, selloNuevo);
            Assert.NotEqual(Guid.Empty, selloNuevo);
            Assert.Empty(await RevocadosDeAsync(id)); // logout-all no usa la lista de revocados

            foreach (var token in new[] { a, b })
            {
                foreach (var (metodo, ruta) in Protegidos.Where(p => p.Metodo == "GET"))
                {
                    using var r = await EnviarAsync(client, metodo, ruta, token);
                    await Http.AssertNoAutenticadoAsync(r);
                }
            }

            // Un login nuevo funciona y lleva el sello nuevo.
            var c = await Http.TokenAsync(client, email, password);
            Assert.Equal(selloNuevo.ToString("D"), TokensDePrueba.LeerPayload(c).GetProperty("sst").GetString());
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/auth/me", c));
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/docentes/me/asignaturas", c));

            // La sesión de otro usuario (demo) no se ve afectada.
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/auth/me", demo));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    // =====================================================================================================
    // Reinicio de la API: el estado vive en la base, no en memoria
    // =====================================================================================================

    [Fact]
    public async Task Reinicio_TokenRevocadoSigue401YElValidoSigue200()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            string revocado;
            string valido;
            var primera = new E2EApiFactory();
            try
            {
                using var client = primera.CreateClient();
                revocado = await Http.TokenAsync(client, email, password);
                valido = await Http.TokenAsync(client, email, password);
                using var logout = await LogoutAsync(client, revocado);
                Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            }
            finally
            {
                await primera.DisposeAsync();
            }

            await using var segunda = new E2EApiFactory(); // host nuevo: contenedor, cachés y estado en memoria nuevos
            using var client2 = segunda.CreateClient();

            using (var me = await Http.GetAsync(client2, "/api/auth/me", revocado))
            {
                await Http.AssertNoAutenticadoAsync(me);
            }

            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client2, "GET", "/api/auth/me", valido));
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client2, "GET", "/api/estudiantes/me/matriculas", valido));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    [Fact]
    public async Task Reinicio_UsuarioDesactivadoSigue401_YAlReactivarloVuelve200()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Docente);
        try
        {
            string token;
            await using (var primera = new E2EApiFactory())
            {
                using var client = primera.CreateClient();
                token = await Http.TokenAsync(client, email, password);
                Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/auth/me", token));
                await AulaCheckDbE2EFixture.CambiarActivoQaAsync(id, activo: false);
                Assert.Equal(HttpStatusCode.Unauthorized, await CodigoAsync(client, "GET", "/api/auth/me", token));
            }

            await using (var segunda = new E2EApiFactory())
            {
                using var client = segunda.CreateClient();
                using (var me = await Http.GetAsync(client, "/api/auth/me", token))
                {
                    await Http.AssertNoAutenticadoAsync(me);
                }

                using (var asignaturas = await Http.GetAsync(client, "/api/docentes/me/asignaturas", token))
                {
                    await Http.AssertNoAutenticadoAsync(asignaturas);
                }
            }

            await AulaCheckDbE2EFixture.CambiarActivoQaAsync(id, activo: true);

            await using (var tercera = new E2EApiFactory())
            {
                using var client = tercera.CreateClient();
                Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client, "GET", "/api/auth/me", token));
            }
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    [Fact]
    public async Task Reinicio_DespuesDeLogoutAllLosTokensAnterioresSiguen401()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Administrador);
        try
        {
            string a;
            string b;
            await using (var primera = new E2EApiFactory())
            {
                using var client = primera.CreateClient();
                a = await Http.TokenAsync(client, email, password);
                b = await Http.TokenAsync(client, email, password);
                using var logoutAll = await LogoutAllAsync(client, a);
                Assert.Equal(HttpStatusCode.NoContent, logoutAll.StatusCode);
            }

            await using var segunda = new E2EApiFactory();
            using var client2 = segunda.CreateClient();
            foreach (var token in new[] { a, b })
            {
                using var r = await Http.GetAsync(client2, "/api/usuarios", token);
                await Http.AssertNoAutenticadoAsync(r);
            }

            var c = await Http.TokenAsync(client2, email, password);
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client2, "GET", "/api/usuarios", c));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    // =====================================================================================================
    // Concurrencia
    // =====================================================================================================

    [Fact]
    public async Task Concurrencia_LogoutsSimultaneosConElMismoToken_Ningun500_YExactamenteUnaFila()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            string token;
            using (var login = fixture.Factory.CreateClient())
            {
                token = await Http.TokenAsync(login, email, password);
            }

            var logsAntes = fixture.Factory.Logs.Entradas.Count;
            var codigos = await SimultaneasAsync(Concurrencia, async _ =>
            {
                using var client = fixture.Factory.CreateClient();
                return await CodigoAsync(client, "POST", "/api/auth/logout", token);
            });

            Assert.All(codigos, c => Assert.True(c is HttpStatusCode.NoContent or HttpStatusCode.Unauthorized, $"Código inesperado: {(int)c}"));
            Assert.Contains(HttpStatusCode.NoContent, codigos);

            // Regresión D-05 (D-1 de docs/qa/fase-4a-resultados.md): la revocación es ahora un INSERT ... WHERE NOT EXISTS
            // atómico, así que la carrera ya no produce violaciones de unicidad. Se exige 0 entradas de nivel Error y
            // que el jti no aparezca en NINGUNA entrada de log (de ningún nivel) de la ráfaga.
            var todas = fixture.Factory.Logs.Entradas.Skip(logsAntes).ToList();
            var errores = todas.Count(e => e.Nivel >= LogLevel.Error);
            var conJti = todas.Count(e => e.TextoCompleto.Contains(Jti(token), StringComparison.Ordinal));
            output.WriteLine($"Entradas de la ráfaga: {todas.Count}; de nivel Error o superior: {errores}; con el jti: {conJti}.");
            Assert.Equal(0, errores);
            Assert.DoesNotContain(UltimosLogsDeRafaga, e => e.Nivel >= LogLevel.Error);
            Assert.Equal(0, conJti);
            var fila = Assert.Single(await RevocadosDeAsync(id));
            Assert.Equal(Jti(token), (string)fila["Jti"]!);
            Assert.Single(await AulaCheckDbE2EFixture.ConsultarAsync("SELECT Id FROM seguridad.TokensRevocados WHERE Jti = @j", ("@j", Jti(token))));

            using var despues = fixture.Factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, await CodigoAsync(despues, "GET", "/api/auth/me", token));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    [Fact]
    public async Task Concurrencia_LogoutAllSimultaneos_Ningun500_YTodosLosTokensAnterioresQuedanInvalidos()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Docente);
        try
        {
            var tokens = new List<string>();
            using (var login = fixture.Factory.CreateClient())
            {
                for (var i = 0; i < 4; i++)
                {
                    tokens.Add(await Http.TokenAsync(login, email, password));
                }
            }

            var selloAnterior = await SelloEnBaseAsync(id);

            var codigos = await SimultaneasAsync(Concurrencia, async i =>
            {
                using var client = fixture.Factory.CreateClient();
                return await CodigoAsync(client, "POST", "/api/auth/logout-all", tokens[i % tokens.Count]);
            });

            Assert.All(codigos, c => Assert.True(c is HttpStatusCode.NoContent or HttpStatusCode.Unauthorized, $"Código inesperado: {(int)c}"));
            Assert.Contains(HttpStatusCode.NoContent, codigos);
            Assert.DoesNotContain(UltimosLogsDeRafaga, e => e.Nivel >= LogLevel.Error);
            Assert.NotEqual(selloAnterior, await SelloEnBaseAsync(id));
            Assert.Empty(await RevocadosDeAsync(id));

            using var client2 = fixture.Factory.CreateClient();
            foreach (var token in tokens)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, await CodigoAsync(client2, "GET", "/api/auth/me", token));
            }

            var nuevo = await Http.TokenAsync(client2, email, password);
            Assert.Equal(HttpStatusCode.OK, await CodigoAsync(client2, "GET", "/api/auth/me", nuevo));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    [Fact]
    public async Task Concurrencia_PeticionesAMeDuranteLogoutAll_Ningun500_YDespuesTodas401()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            string t1;
            string t2;
            using (var login = fixture.Factory.CreateClient())
            {
                t1 = await Http.TokenAsync(login, email, password);
                t2 = await Http.TokenAsync(login, email, password);
            }

            const int lecturas = 40;
            var codigos = await SimultaneasAsync(lecturas + 1, async i =>
            {
                using var client = fixture.Factory.CreateClient();
                return i == lecturas / 2
                    ? ("logout-all", await CodigoAsync(client, "POST", "/api/auth/logout-all", t1))
                    : ("me", await CodigoAsync(client, "GET", "/api/auth/me", i % 2 == 0 ? t1 : t2));
            });

            Assert.Equal(HttpStatusCode.NoContent, Assert.Single(codigos, c => c.Item1 == "logout-all").Item2);
            Assert.DoesNotContain(UltimosLogsDeRafaga, e => e.Nivel >= LogLevel.Error);
            Assert.All(codigos.Where(c => c.Item1 == "me"), c => Assert.True(c.Item2 is HttpStatusCode.OK or HttpStatusCode.Unauthorized, $"Código inesperado: {(int)c.Item2}"));

            var despues = await SimultaneasAsync(20, async i =>
            {
                using var client = fixture.Factory.CreateClient();
                return await CodigoAsync(client, "GET", "/api/auth/me", i % 2 == 0 ? t1 : t2);
            });
            Assert.All(despues, c => Assert.Equal(HttpStatusCode.Unauthorized, c));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id);
        }
    }

    // =====================================================================================================
    // Limpieza de revocaciones vencidas
    // =====================================================================================================

    [Fact]
    public async Task Logout_EliminaLosVencidosDelMismoUsuario_ConservaVigentesYLosDeOtrosUsuarios()
    {
        var (id, email, password) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        var (otroId, _, _) = await AulaCheckDbE2EFixture.CrearUsuarioTemporalAsync(RolUsuario.Estudiante);
        try
        {
            var ahora = DateTime.UtcNow;
            var vencido = "qa-vencido-" + Guid.NewGuid().ToString("N");
            var enTolerancia = "qa-tolerancia-" + Guid.NewGuid().ToString("N");
            var vigente = "qa-vigente-" + Guid.NewGuid().ToString("N");
            var vencidoDeOtro = "qa-otro-" + Guid.NewGuid().ToString("N");
            await AulaCheckDbE2EFixture.InsertarTokenRevocadoQaAsync(id, vencido, ahora.AddMinutes(-10));       // más allá del ClockSkew (30 s)
            await AulaCheckDbE2EFixture.InsertarTokenRevocadoQaAsync(id, enTolerancia, ahora.AddSeconds(-10)); // vencido, pero dentro del ClockSkew
            await AulaCheckDbE2EFixture.InsertarTokenRevocadoQaAsync(id, vigente, ahora.AddMinutes(30));
            await AulaCheckDbE2EFixture.InsertarTokenRevocadoQaAsync(otroId, vencidoDeOtro, ahora.AddMinutes(-10));

            using var client = fixture.Factory.CreateClient();
            var token = await Http.TokenAsync(client, email, password);
            using (var logout = await LogoutAsync(client, token))
            {
                Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            }

            var propios = (await RevocadosDeAsync(id)).Select(f => (string)f["Jti"]!).Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(new[] { enTolerancia, vigente, Jti(token) }.Order(StringComparer.Ordinal), propios);
            Assert.DoesNotContain(vencido, propios);

            // La limpieza está acotada al mismo usuario.
            Assert.Equal([vencidoDeOtro], (await RevocadosDeAsync(otroId)).Select(f => (string)f["Jti"]!));
        }
        finally
        {
            await AulaCheckDbE2EFixture.BorrarUsuariosTemporalesAsync(id, otroId);
        }

        Assert.Empty(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT Id FROM seguridad.TokensRevocados WHERE UsuarioId IN (@a, @b)", ("@a", id), ("@b", otroId)));
    }

    [Fact]
    public async Task Integridad_LosUsuariosDemoConservanSuSelloYEstado()
    {
        // Las pruebas de esta colección no tocan el sello ni el estado de los usuarios demo (además lo verifica el
        // fixture al terminar). Aquí se comprueba el estado en este punto de la ejecución.
        Assert.Equal(fixture.SesionesNoQaIniciales, await AulaCheckDbE2EFixture.LeerSesionesNoQaAsync());
        Assert.Empty(await AulaCheckDbE2EFixture.ConsultarAsync(
            "SELECT t.Id FROM seguridad.TokensRevocados t JOIN seguridad.Usuarios u ON u.Id = t.UsuarioId WHERE u.Email NOT LIKE @d",
            ("@d", "%" + AulaCheckDbE2EFixture.DominioQa)));
    }
}
