using Microsoft.Data.SqlClient;

namespace AulaCheck.DatabaseTests.Infraestructura;

/// <summary>Aserciones sobre errores de SQL Server.</summary>
public static class SqlAssert
{
    /// <summary>Clave duplicada en índice único (2601) o restricción UNIQUE/PK (2627).</summary>
    public static readonly int[] Duplicado = [2601, 2627];

    /// <summary>Conflicto con FOREIGN KEY o CHECK.</summary>
    public static readonly int[] Restriccion = [547];

    /// <summary>
    /// Ejecuta <paramref name="accion"/> y exige una <see cref="SqlException"/> (directa o envuelta, p. ej. en
    /// DbUpdateException) con uno de los números indicados y cuyo mensaje mencione <paramref name="objeto"/>
    /// (nombre del índice o restricción).
    /// </summary>
    public static SqlException Falla(Action accion, int[] numeros, string objeto)
    {
        ArgumentNullException.ThrowIfNull(accion);
        Exception? capturada = null;
        try
        {
            accion();
        }
#pragma warning disable CA1031 // Se captura cualquier excepción para inspeccionarla.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            capturada = ex;
        }

        Assert.True(capturada is not null, $"Se esperaba un error de SQL Server ({string.Join("/", numeros)}) por '{objeto}', pero la operación se completó.");

        var sql = Buscar(capturada);
        Assert.True(sql is not null, $"Se esperaba SqlException, pero se obtuvo: {capturada}");
        Assert.Contains(sql.Number, numeros);
        Assert.Contains(objeto, sql.Message, StringComparison.Ordinal);
        return sql;
    }

    private static SqlException? Buscar(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is SqlException sql)
            {
                return sql;
            }

            ex = ex.InnerException;
        }

        return null;
    }
}
