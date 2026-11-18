using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Infrastructure.Persistence.Seed;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AulaCheck.Infrastructure.Persistence;

/// <summary>Registro de la persistencia (EF Core + SQL Server) restringida a la base <c>AulaCheckDB</c>.</summary>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>Nombre de la cadena de conexión en <c>ConnectionStrings</c>.</summary>
    public const string ConnectionStringName = "AulaCheckDb";

    /// <summary>Única base de datos permitida (comparación ordinal, sensible a mayúsculas).</summary>
    public const string BaseDeDatosPermitida = "AulaCheckDB";

    /// <summary>Base de datos del entorno "Feria" (publicación controlada).</summary>
    public const string BaseDeDatosFeria = "AulaCheckFeria";

    /// <summary>Base de datos del entorno "Jitsi" (pruebas de la integración real con JaaS; copia de la de feria).</summary>
    public const string BaseDeDatosJitsi = "AulaCheckJitsi";

    /// <summary>Lista blanca exacta de bases permitidas (comparación ordinal, sensible a mayúsculas).</summary>
    public static readonly IReadOnlyList<string> BasesDeDatosPermitidas = [BaseDeDatosPermitida, BaseDeDatosFeria, BaseDeDatosJitsi];

    /// <summary>Clave de configuración que activa la siembra de datos demo.</summary>
    public const string SeedDemoDataKey = "Database:SeedDemoData";

    /// <summary>Clave opcional con la contraseña de los usuarios sembrados (mínimo 12 caracteres).</summary>
    public const string SeedPasswordKey = "Database:SeedPassword";

    /// <summary>Longitud mínima de <c>Database:SeedPassword</c>.</summary>
    public const int SeedPasswordLongitudMinima = 12;

    /// <summary>
    /// Registra <see cref="AulaCheckDbContext"/>.
    /// <list type="bullet">
    /// <item>Si existe <c>ConnectionStrings:AulaCheckDb</c>, exige que el Initial Catalog sea exactamente
    /// <c>AulaCheckDB</c> y que use autenticación de Windows; si no, lanza <see cref="InvalidOperationException"/>.</item>
    /// <item>Si no existe, la aplicación arranca igual, pero el DbContext falla con un mensaje claro al usarlo.</item>
    /// <item>Si <c>Database:SeedDemoData</c> es <c>true</c>, configura la siembra idempotente de datos demo
    /// (se ejecuta al aplicar migraciones, p. ej. con <c>scripts/db-update.ps1</c>).</item>
    /// </list>
    /// </summary>
    /// <exception cref="InvalidOperationException">Si la cadena de conexión apunta a otra base o no usa seguridad integrada.</exception>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Contraseña de siembra opcional: si es demasiado corta, la API no arranca (el mensaje no incluye el valor).
        var seedPassword = configuration[SeedPasswordKey];
        if (string.IsNullOrEmpty(seedPassword))
        {
            seedPassword = null;
        }
        else if (seedPassword.Length < SeedPasswordLongitudMinima)
        {
            throw new InvalidOperationException(
                $"'{SeedPasswordKey}' debe tener al menos {SeedPasswordLongitudMinima} caracteres.");
        }

        var connectionString = configuration.GetConnectionString(ConnectionStringName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // Sin cadena (p. ej. Production en las pruebas): no se falla al arrancar, solo al usar el contexto.
            services.AddDbContext<AulaCheckDbContext>((_, _) => throw new InvalidOperationException(
                $"No hay cadena de conexión 'ConnectionStrings:{ConnectionStringName}' configurada. " +
                $"La persistencia de AulaCheck no está disponible en este entorno (base esperada: {BaseDeDatosPermitida})."));
            return services;
        }

        ValidarCadenaDeConexion(connectionString);
        var sembrarDatosDemo = bool.TryParse(configuration[SeedDemoDataKey], out var seed) && seed;

        services.AddDbContext<AulaCheckDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(AulaCheckDbContext).Assembly.GetName().Name);
                // Reintentos moderados ante fallos transitorios de SQL Server.
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
            });

            // Las violaciones de índice único (2601/2627) son esperadas y la aplicación las traduce a 409.
            // EF Core registraría SaveChangesFailed como Error con el valor duplicado (dato personal),
            // así que se baja a Debug. No se activa EnableSensitiveDataLogging.
            options.ConfigureWarnings(w => w.Log((CoreEventId.SaveChangesFailed, LogLevel.Debug)));

            if (sembrarDatosDemo)
            {
                var seeder = new DemoDataSeeder(sp.GetRequiredService<IPasswordHasher>(), seedPassword);
                options.UseSeeding((context, _) => seeder.Seed(context));
                options.UseAsyncSeeding((context, _, cancellationToken) => seeder.SeedAsync(context, cancellationToken));
            }
        });

        return services;
    }

    /// <summary>Valida que la cadena apunte exactamente a <c>AulaCheckDB</c> con seguridad integrada.</summary>
    /// <exception cref="InvalidOperationException">Si la cadena no cumple la política de aislamiento.</exception>
    internal static void ValidarCadenaDeConexion(string connectionString)
    {
        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or KeyNotFoundException)
        {
            throw new InvalidOperationException(
                $"La cadena de conexión '{ConnectionStringName}' no tiene un formato válido.", ex);
        }

        if (!BasesDeDatosPermitidas.Contains(builder.InitialCatalog, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"La cadena de conexión '{ConnectionStringName}' apunta a la base '{builder.InitialCatalog}'. " +
                $"AulaCheck solo puede usar una de estas bases: {string.Join(", ", BasesDeDatosPermitidas)}.");
        }

        if (!builder.IntegratedSecurity)
        {
            throw new InvalidOperationException(
                $"La cadena de conexión '{ConnectionStringName}' debe usar autenticación de Windows (Integrated Security=True).");
        }
    }
}
