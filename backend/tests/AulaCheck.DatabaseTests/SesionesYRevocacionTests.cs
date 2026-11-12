using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.DatabaseTests.Infraestructura;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.DatabaseTests;

/// <summary>
/// Fase 4 (parte A): columna <c>Usuarios.SelloSeguridad</c>, tabla <c>seguridad.TokensRevocados</c> y el repositorio
/// <c>SesionesRepository</c> contra AulaCheckDB. Todo dentro de la transacción de la prueba (rollback al terminar)
/// y SOLO con usuarios creados dentro de ella: los usuarios demo no se modifican.
/// </summary>
[Collection(BaseDePruebas.NombreColeccion)]
public sealed class SesionesYRevocacionTests(AislamientoFixture fixture) : PruebaTransaccional(fixture)
{
    private Usuario NuevoUsuario()
    {
        var u = new Usuario($"qa-{Unico()}@qa.aulacheck.test", "hash-qa", "[QA] Temporal", RolUsuario.Estudiante, Base);
        Db.Usuarios.Add(u);
        Db.SaveChanges();
        return u;
    }

    /// <summary>
    /// El repositorio es <c>internal</c>: se instancia por reflexión con el DbContext de la prueba, para que trabaje
    /// dentro de la misma transacción.
    /// </summary>
    private ISesionesRepository Repositorio()
    {
        var tipo = typeof(AulaCheckDbContext).Assembly.GetType("AulaCheck.Infrastructure.Repositories.SesionesRepository", throwOnError: true)!;
        return (ISesionesRepository)Activator.CreateInstance(tipo, Db)!;
    }

    private int ScalarInt(string sql) => Db.Database.SqlQueryRaw<int>(sql).AsEnumerable().Single();

    // ---------- Estructura ----------

    [Fact]
    public void SelloSeguridad_UniqueidentifierNotNullConDefaultNewId()
    {
        var fila = Db.Database.SqlQueryRaw<string>(
            """
            SELECT CONCAT(t.name, '|', c.is_nullable, '|', dc.definition) AS [Value]
            FROM sys.columns c
            JOIN sys.types t ON t.user_type_id = c.user_type_id
            LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
            WHERE c.object_id = OBJECT_ID('seguridad.Usuarios') AND c.name = 'SelloSeguridad'
            """).AsEnumerable().Single();

        Assert.Equal("uniqueidentifier|0|(newid())", fila);
    }

    [Fact]
    public void TokensRevocados_ColumnasTiposYDefaults()
    {
        var columnas = Db.Database.SqlQueryRaw<string>(
            """
            SELECT CONCAT(c.name, '|', t.name, '|', c.max_length, '|', c.is_nullable, '|', c.is_identity, '|', ISNULL(dc.definition, '')) AS [Value]
            FROM sys.columns c
            JOIN sys.types t ON t.user_type_id = c.user_type_id
            LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
            WHERE c.object_id = OBJECT_ID('seguridad.TokensRevocados')
            """).ToList().Order(StringComparer.Ordinal);

        Assert.Equal(
            new[]
            {
                "ExpiraEnUtc|datetime2|8|0|0|",
                "Id|bigint|8|0|1|",
                "Jti|nvarchar|128|0|0|",               // nvarchar(64) = 128 bytes
                "RevocadoEnUtc|datetime2|8|0|0|(sysutcdatetime())",
                "UsuarioId|int|4|0|0|",
            },
            columnas);
    }

    [Theory]
    [InlineData("PK_TokensRevocados", true, "Id")]
    [InlineData("UX_TokensRevocados_Jti", true, "Jti")]
    [InlineData("IX_TokensRevocados_UsuarioId_ExpiraEnUtc", false, "UsuarioId,ExpiraEnUtc")]
    [InlineData("IX_TokensRevocados_ExpiraEnUtc", false, "ExpiraEnUtc")]
    public void TokensRevocados_Indices(string indice, bool unico, string columnas)
    {
        var real = Db.Database.SqlQuery<string>(
            $"""
            SELECT CONCAT(i.is_unique, '|', STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal)) AS [Value]
            FROM sys.indexes i
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.object_id = OBJECT_ID('seguridad.TokensRevocados') AND i.name = {indice}
            GROUP BY i.is_unique
            """).AsEnumerable().Single();

        Assert.Equal($"{(unico ? 1 : 0)}|{columnas}", real);
    }

    [Fact]
    public void TokensRevocados_EstaVacia()
    {
        Assert.Equal(0, ScalarInt("SELECT COUNT(*) AS [Value] FROM seguridad.TokensRevocados"));
    }

    [Fact]
    public void UsuariosExistentes_TienenSellosDistintosYNoVacios()
    {
        var total = ScalarInt("SELECT COUNT(*) AS [Value] FROM seguridad.Usuarios");
        var distintos = ScalarInt("SELECT COUNT(DISTINCT SelloSeguridad) AS [Value] FROM seguridad.Usuarios");
        var vacios = ScalarInt("SELECT COUNT(*) AS [Value] FROM seguridad.Usuarios WHERE SelloSeguridad = '00000000-0000-0000-0000-000000000000'");

        Assert.Equal(total, distintos);
        Assert.Equal(0, vacios);
    }

    // ---------- Defaults y restricciones (dentro de la transacción) ----------

    [Fact]
    public void InsercionManualDeUsuario_SinSello_RecibeUnGuidNuevo()
    {
        var email = $"qa-{Unico()}@qa.aulacheck.test";
        Db.Database.ExecuteSql(
            $"INSERT INTO seguridad.Usuarios (Email, PasswordHash, NombreCompleto, Rol, Activo, CreadoEnUtc, IntentosFallidosConsecutivos) VALUES ({email}, 'hash-qa', '[QA] Manual', 'Estudiante', 1, SYSUTCDATETIME(), 0)");

        var sello = Db.Usuarios.AsNoTracking().Where(u => u.Email == email).Select(u => u.SelloSeguridad).Single();
        Assert.NotEqual(Guid.Empty, sello);
    }

    [Fact]
    public void SelloSeguridadNulo_SeRechaza()
    {
        var u = NuevoUsuario();

        SqlAssert.Falla(
            () => Db.Database.ExecuteSql($"UPDATE seguridad.Usuarios SET SelloSeguridad = NULL WHERE Id = {u.Id}"),
            [515],
            "SelloSeguridad");
    }

    [Fact]
    public void UsuarioNuevoDesdeElDominio_GuardaSuSello()
    {
        var u = NuevoUsuario();

        Assert.Equal(u.SelloSeguridad, Db.Usuarios.AsNoTracking().Where(x => x.Id == u.Id).Select(x => x.SelloSeguridad).Single());
    }

    [Fact]
    public void InsercionManualDeToken_SinRevocadoEnUtc_UsaSysUtcDateTime()
    {
        var u = NuevoUsuario();
        var jti = "qa-" + Unico();
        var antes = ScalarDate("SELECT SYSUTCDATETIME() AS [Value]");

        Db.Database.ExecuteSql($"INSERT INTO seguridad.TokensRevocados (Jti, UsuarioId, ExpiraEnUtc) VALUES ({jti}, {u.Id}, {Base})");

        var revocado = Db.TokensRevocados.AsNoTracking().Where(t => t.Jti == jti).Select(t => t.RevocadoEnUtc).Single();
        Assert.InRange(revocado, antes.AddSeconds(-1), antes.AddSeconds(30));
    }

    private DateTime ScalarDate(string sql) => Db.Database.SqlQueryRaw<DateTime>(sql).AsEnumerable().Single();

    [Fact]
    public void Token_JtiRepetido_SeRechaza()
    {
        var u = NuevoUsuario();
        var jti = "qa-" + Unico();
        Db.TokensRevocados.Add(new TokenRevocado(jti, u.Id, Base, Base));
        Db.SaveChanges();
        Db.TokensRevocados.Add(new TokenRevocado(jti, u.Id, Base.AddHours(1), Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_TokensRevocados_Jti");
    }

    [Fact]
    public void Token_JtiRepetidoDeOtroUsuario_TambienSeRechaza()
    {
        var a = NuevoUsuario();
        var b = NuevoUsuario();
        var jti = "qa-" + Unico();
        Db.TokensRevocados.Add(new TokenRevocado(jti, a.Id, Base, Base));
        Db.SaveChanges();
        Db.TokensRevocados.Add(new TokenRevocado(jti, b.Id, Base, Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Duplicado, "UX_TokensRevocados_Jti");
    }

    [Fact]
    public void Token_ConUsuarioInexistente_SeRechaza()
    {
        var inexistente = Db.Usuarios.Max(u => u.Id) + 1000;
        Db.TokensRevocados.Add(new TokenRevocado("qa-" + Unico(), inexistente, Base, Base));

        SqlAssert.Falla(() => Db.SaveChanges(), SqlAssert.Restriccion, "FK_TokensRevocados_Usuarios_UsuarioId");
    }

    [Fact]
    public void UsuarioConTokensRevocados_NoSePuedeBorrar_NoAction()
    {
        var u = NuevoUsuario();
        Db.TokensRevocados.Add(new TokenRevocado("qa-" + Unico(), u.Id, Base, Base));
        Db.SaveChanges();

        SqlAssert.Falla(
            () => Db.Usuarios.Where(x => x.Id == u.Id).ExecuteDelete(),
            SqlAssert.Restriccion,
            "FK_TokensRevocados_Usuarios_UsuarioId");
    }

    [Fact]
    public void UsuarioConTokensRevocados_SeBorraSiAntesSeBorranSusTokens()
    {
        // Es el orden de limpieza que usan las pruebas E2E con sus usuarios temporales.
        var u = NuevoUsuario();
        Db.TokensRevocados.Add(new TokenRevocado("qa-" + Unico(), u.Id, Base, Base));
        Db.SaveChanges();

        Assert.Equal(1, Db.TokensRevocados.Where(t => t.UsuarioId == u.Id).ExecuteDelete());
        Assert.Equal(1, Db.Usuarios.Where(x => x.Id == u.Id).ExecuteDelete());
    }

    [Fact]
    public void Token_JtiDe65Caracteres_LaBaseLoRechaza()
    {
        var u = NuevoUsuario();
        var jti = new string('q', 65);

        SqlAssert.Falla(
            () => Db.Database.ExecuteSql($"INSERT INTO seguridad.TokensRevocados (Jti, UsuarioId, ExpiraEnUtc) VALUES ({jti}, {u.Id}, {Base})"),
            [2628],
            "Jti");
    }

    // ---------- SesionesRepository contra AulaCheckDB ----------

    [Fact]
    public async Task Repositorio_ObtenerEstadoSesion_DevuelveActivoYSello()
    {
        var u = NuevoUsuario();
        var repo = Repositorio();

        var estado = await repo.ObtenerEstadoSesionAsync(u.Id);

        Assert.Equal(new EstadoSesionUsuario(u.Id, true, u.SelloSeguridad), estado);
        Assert.Null(await repo.ObtenerEstadoSesionAsync(Db.Usuarios.Max(x => x.Id) + 1000));
    }

    [Fact]
    public async Task Repositorio_ObtenerEstadoSesion_UsuarioInactivo()
    {
        var u = NuevoUsuario();
        u.Desactivar();
        Db.SaveChanges();

        var estado = await Repositorio().ObtenerEstadoSesionAsync(u.Id);

        Assert.NotNull(estado);
        Assert.False(estado.Activo);
    }

    [Fact]
    public async Task Repositorio_Revocar_GuardaElTokenYEsIdempotente()
    {
        var u = NuevoUsuario();
        var repo = Repositorio();
        var jti = "qa-" + Unico();
        var exp = new DateTime(2030, 1, 15, 15, 0, 0, DateTimeKind.Utc);

        Assert.False(await repo.EstaRevocadoAsync(jti));
        await repo.RevocarAsync(new TokenRevocado(jti, u.Id, exp, Base), Base.AddSeconds(-30));
        await repo.RevocarAsync(new TokenRevocado(jti, u.Id, exp, Base), Base.AddSeconds(-30)); // segunda vez: sin error

        Assert.True(await repo.EstaRevocadoAsync(jti));
        var fila = Assert.Single(Db.TokensRevocados.AsNoTracking().Where(t => t.UsuarioId == u.Id).ToList());
        Assert.Equal(jti, fila.Jti);
        Assert.Equal(exp, fila.ExpiraEnUtc);
        Assert.Equal(Base, fila.RevocadoEnUtc);
    }

    [Fact]
    public async Task Repositorio_Revocar_EliminaSoloLosVencidosAntesDelCorteDelMismoUsuario()
    {
        var u = NuevoUsuario();
        var otro = NuevoUsuario();
        var corte = Base.AddSeconds(-30);
        Db.TokensRevocados.AddRange(
            new TokenRevocado("qa-vencido-" + Unico(), u.Id, corte.AddTicks(-1), Base.AddHours(-2)),
            new TokenRevocado("qa-en-corte-" + Unico(), u.Id, corte, Base.AddHours(-2)),          // ExpiraEnUtc == corte: se conserva (<)
            new TokenRevocado("qa-vigente-" + Unico(), u.Id, Base.AddHours(1), Base.AddHours(-2)),
            new TokenRevocado("qa-otro-" + Unico(), otro.Id, Base.AddHours(-5), Base.AddHours(-6)));
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        await Repositorio().RevocarAsync(new TokenRevocado("qa-nuevo-" + Unico(), u.Id, Base.AddHours(1), Base), corte);

        var propios = Db.TokensRevocados.AsNoTracking().Where(t => t.UsuarioId == u.Id).Select(t => t.Jti).ToList();
        Assert.Equal(3, propios.Count);
        Assert.DoesNotContain(propios, j => j.StartsWith("qa-vencido-", StringComparison.Ordinal));
        Assert.Contains(propios, j => j.StartsWith("qa-en-corte-", StringComparison.Ordinal));
        Assert.Contains(propios, j => j.StartsWith("qa-vigente-", StringComparison.Ordinal));
        Assert.Contains(propios, j => j.StartsWith("qa-nuevo-", StringComparison.Ordinal));
        Assert.Equal(1, Db.TokensRevocados.Count(t => t.UsuarioId == otro.Id));
    }

    [Fact]
    public async Task Repositorio_RotarSello_CambiaSoloElSello()
    {
        var u = NuevoUsuario();
        var antes = Db.Usuarios.AsNoTracking().Single(x => x.Id == u.Id);

        Assert.True(await Repositorio().RotarSelloSeguridadAsync(u.Id));

        var despues = Db.Usuarios.AsNoTracking().Single(x => x.Id == u.Id);
        Assert.NotEqual(antes.SelloSeguridad, despues.SelloSeguridad);
        Assert.NotEqual(Guid.Empty, despues.SelloSeguridad);
        Assert.Equal(
            (antes.Email, antes.PasswordHash, antes.NombreCompleto, antes.Rol, antes.Activo, antes.UltimoAccesoUtc, antes.IntentosFallidosConsecutivos, antes.BloqueadoHastaUtc),
            (despues.Email, despues.PasswordHash, despues.NombreCompleto, despues.Rol, despues.Activo, despues.UltimoAccesoUtc, despues.IntentosFallidosConsecutivos, despues.BloqueadoHastaUtc));
    }

    [Fact]
    public async Task Repositorio_RotarSello_SoloAfectaAlUsuarioIndicado()
    {
        var u = NuevoUsuario();
        var otro = NuevoUsuario();
        var selloOtro = otro.SelloSeguridad;
        var sellosDemo = Db.Usuarios.AsNoTracking().Where(x => x.Id != u.Id && x.Id != otro.Id).OrderBy(x => x.Id).Select(x => x.SelloSeguridad).ToList();

        await Repositorio().RotarSelloSeguridadAsync(u.Id);

        Assert.Equal(selloOtro, Db.Usuarios.AsNoTracking().Where(x => x.Id == otro.Id).Select(x => x.SelloSeguridad).Single());
        Assert.Equal(sellosDemo, Db.Usuarios.AsNoTracking().Where(x => x.Id != u.Id && x.Id != otro.Id).OrderBy(x => x.Id).Select(x => x.SelloSeguridad).ToList());
    }

    [Fact]
    public async Task Repositorio_RotarSello_UsuarioInexistente_False()
    {
        Assert.False(await Repositorio().RotarSelloSeguridadAsync(Db.Usuarios.Max(x => x.Id) + 1000));
    }
}
