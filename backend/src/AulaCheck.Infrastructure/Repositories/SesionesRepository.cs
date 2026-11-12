using System.Data;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AulaCheck.Infrastructure.Repositories;

/// <summary>
/// Implementación EF Core de <see cref="ISesionesRepository"/>. Las lecturas se hacen en cada petición autenticada:
/// son proyecciones sin rastreo sobre la clave primaria de <c>Usuarios</c> y el índice único de <c>TokensRevocados.Jti</c>.
/// </summary>
internal sealed class SesionesRepository(AulaCheckDbContext db) : ISesionesRepository
{
    private DbSet<TokenRevocado> TokensRevocados => db.Set<TokenRevocado>();

    /// <inheritdoc />
    public Task<EstadoSesionUsuario?> ObtenerEstadoSesionAsync(int usuarioId, CancellationToken cancellationToken = default)
        => db.Usuarios.AsNoTracking()
            .Where(u => u.Id == usuarioId)
            .Select(u => new EstadoSesionUsuario(u.Id, u.Activo, u.SelloSeguridad))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    /// <remarks>El <c>jti</c> se recorta igual que al revocarlo (<see cref="TokenRevocado"/>): observación O-3.</remarks>
    public Task<bool> EstaRevocadoAsync(string jti, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(jti);
        var normalizado = jti.Trim();
        return TokensRevocados.AsNoTracking().AnyAsync(t => t.Jti == normalizado, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// La inserción es una sola sentencia atómica e idempotente (<c>INSERT ... SELECT ... WHERE NOT EXISTS</c> con
    /// <c>UPDLOCK, HOLDLOCK</c> sobre el índice único del <c>jti</c>). Con logouts simultáneos del mismo token, las
    /// sentencias se serializan sobre ese rango de clave: solo la primera inserta y las demás no hacen nada, sin
    /// excepciones ni registros de error de EF Core (defecto D-05). También es segura ante los reintentos de la
    /// estrategia de ejecución. Todos los valores van como parámetros tipados; nunca se concatena texto.
    /// </remarks>
    public async Task RevocarAsync(TokenRevocado token, DateTime vencidosAntesDeUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        // Limpieza acotada al mismo usuario (índice por UsuarioId): la tabla no crece sin límite.
        var usuarioId = token.UsuarioId;
        await TokensRevocados
            .Where(t => t.UsuarioId == usuarioId && t.ExpiraEnUtc < vencidosAntesDeUtc)
            .ExecuteDeleteAsync(cancellationToken);

        // El jti ya viene recortado por el dominio, igual que en las consultas (O-3).
        // Cada aparición usa su propio parámetro: un mismo DbParameter no puede añadirse dos veces al comando.
        var jtiInsertar = ParametroJti("@jtiInsertar", token.Jti);
        var jtiExistente = ParametroJti("@jtiExistente", token.Jti);
        var usuario = new SqlParameter("@usuarioId", SqlDbType.Int) { Value = usuarioId };
        var expira = new SqlParameter("@expiraEnUtc", SqlDbType.DateTime2) { Value = token.ExpiraEnUtc };
        var revocado = new SqlParameter("@revocadoEnUtc", SqlDbType.DateTime2) { Value = token.RevocadoEnUtc };

        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO [seguridad].[TokensRevocados] ([Jti], [UsuarioId], [ExpiraEnUtc], [RevocadoEnUtc])
                SELECT {jtiInsertar}, {usuario}, {expira}, {revocado}
                WHERE NOT EXISTS (
                    SELECT 1 FROM [seguridad].[TokensRevocados] WITH (UPDLOCK, HOLDLOCK)
                    WHERE [Jti] = {jtiExistente});
                """,
                cancellationToken);
        }
        catch (SqlException ex) when (EsViolacionDeUnicidad(ex))
        {
            // Red de seguridad (con UPDLOCK/HOLDLOCK no debería ocurrir): otra petición ya registró el mismo jti y el
            // resultado es el mismo, el token queda revocado. Éxito idempotente. Cualquier otro error se propaga.
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Una sola sentencia UPDATE (sin leer la entidad ni usar tokens de concurrencia): con peticiones simultáneas,
    /// cada una escribe un sello nuevo y la última gana; ninguna falla. Equivale a <see cref="Usuario.RotarSelloSeguridad"/>.
    /// </remarks>
    public async Task<bool> RotarSelloSeguridadAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        var nuevoSello = Guid.NewGuid();
        var filas = await db.Usuarios
            .Where(u => u.Id == usuarioId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.SelloSeguridad, nuevoSello), cancellationToken);
        return filas > 0;
    }

    private static SqlParameter ParametroJti(string nombre, string jti)
        => new(nombre, SqlDbType.NVarChar, TokenRevocado.JtiMaxLength) { Value = jti };

    /// <summary>
    /// Indica si el error es una violación de unicidad de SQL Server: 2601 (índice único) o 2627 (restricción
    /// UNIQUE/PRIMARY KEY).
    /// </summary>
    private static bool EsViolacionDeUnicidad(SqlException ex)
        => ex.Number is 2601 or 2627;
}
