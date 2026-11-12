using System.Data.Common;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AulaCheck.Pruebas.Compartido.Sql;

/// <summary>
/// Tiempos de espera y diagnóstico de las pruebas que usan AulaCheckDB (sección "Fallo intermitente" de
/// docs/qa/fase-4b-resultados.md).
/// <para>
/// Causa del fallo intermitente: con presión de memoria en el equipo (compilación limpia, IDE y emulador abiertos)
/// Windows paginó a disco la memoria de SQL Server ("A significant part of SQL Server process memory has been paged
/// out", registro de errores de SQL Server) y la instancia respondió con retrasos de hasta ~90 s. Con el tiempo de
/// espera por defecto (30 s) los comandos de las pruebas fallaban por tiempo de espera.
/// </para>
/// <para>
/// Por eso las pruebas usan tiempos explícitos y holgados (no cambian lo que se verifica) y, si aun así un comando
/// agota el tiempo, el error incluye un diagnóstico de solo lectura (bloqueos y memoria de SQL Server) para que no
/// quede sin explicar.
/// </para>
/// </summary>
public static class DiagnosticoSql
{
    /// <summary>Tiempo de espera de los comandos de las pruebas, en segundos (el valor por defecto es 30).</summary>
    public const int TiempoComandoSegundos = 180;

    /// <summary>Tiempo de espera de conexión, en segundos (el valor por defecto es 15).</summary>
    public const int TiempoConexionSegundos = 60;

    /// <summary>Indica si la excepción es un tiempo de espera agotado de SQL Server (número -2).</summary>
    public static bool EsTiempoAgotado(Exception ex)
        => ex is SqlException { Number: -2 } || ex.InnerException is SqlException { Number: -2 };

    /// <summary>
    /// Devuelve una excepción que conserva la original y añade el diagnóstico (bloqueos en AulaCheckDB, transacciones
    /// abiertas y memoria de SQL Server). Nunca lanza: si el diagnóstico falla, lo indica en el texto.
    /// </summary>
    public static Exception ConDiagnostico(Exception original, string cadenaConexion)
        => new TimeoutException("Tiempo de espera agotado en AulaCheckDB. Diagnóstico: " + Capturar(cadenaConexion), original);

    /// <summary>Diagnóstico de solo lectura (DMV) con una conexión propia y tiempos cortos.</summary>
    public static string Capturar(string cadenaConexion)
    {
        try
        {
            var builder = new SqlConnectionStringBuilder(cadenaConexion) { ConnectTimeout = 10, Pooling = false, InitialCatalog = "AulaCheckDB" };
            using var connection = new SqlConnection(builder.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandTimeout = 10;
            command.CommandText = """
                SELECT 'bloqueo' AS k, CONCAT('waiter=', r.session_id, ' (', ws.program_name, ') blocker=', r.blocking_session_id, ' (', bs.program_name,
                       ', tx=', bs.open_transaction_count, ') wait=', r.wait_type, ' ', r.wait_time, 'ms') AS v
                FROM sys.dm_exec_requests r
                JOIN sys.dm_exec_sessions ws ON ws.session_id = r.session_id
                LEFT JOIN sys.dm_exec_sessions bs ON bs.session_id = r.blocking_session_id
                WHERE r.database_id = DB_ID() AND r.blocking_session_id <> 0
                UNION ALL
                SELECT 'tx-abierta', CONCAT('session=', s.session_id, ' (', s.program_name, ') tx=', s.open_transaction_count, ' status=', s.status)
                FROM sys.dm_exec_sessions s WHERE s.database_id = DB_ID() AND s.open_transaction_count > 0 AND s.session_id <> @@SPID
                UNION ALL
                SELECT 'memoria-sql', CONCAT('en uso=', physical_memory_in_use_kb / 1024, ' MB, utilizacion=', memory_utilization_percentage,
                       '%, fisica baja=', process_physical_memory_low, ', fallos de pagina=', page_fault_count)
                FROM sys.dm_os_process_memory
                UNION ALL
                SELECT 'memoria-sistema', CONCAT('disponible=', available_physical_memory_kb / 1024, ' MB de ', total_physical_memory_kb / 1024,
                       ' MB, estado=', system_memory_state_desc)
                FROM sys.dm_os_sys_memory;
                """;
            var texto = new StringBuilder();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                texto.Append('[').Append(reader.GetString(0)).Append("] ").Append(reader.GetString(1)).Append("; ");
            }

            return texto.Length == 0 ? "sin datos" : texto.ToString();
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or ArgumentException)
        {
            return "diagnóstico no disponible: " + ex.Message;
        }
    }
}

/// <summary>
/// Interceptor de EF Core de las pruebas: si un comando agota el tiempo de espera, lanza el error con el diagnóstico
/// de <see cref="DiagnosticoSql"/> (la excepción original queda como InnerException).
/// </summary>
public sealed class DiagnosticoTiempoAgotadoInterceptor(string cadenaConexion) : DbCommandInterceptor
{
    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (DiagnosticoSql.EsTiempoAgotado(eventData.Exception))
        {
            throw DiagnosticoSql.ConDiagnostico(eventData.Exception, cadenaConexion);
        }
    }

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        CommandFailed(command, eventData);
        return Task.CompletedTask;
    }
}
