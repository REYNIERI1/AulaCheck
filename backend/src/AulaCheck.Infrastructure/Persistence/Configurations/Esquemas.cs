namespace AulaCheck.Infrastructure.Persistence.Configurations;

/// <summary>Esquemas de SQL Server de AulaCheckDB.</summary>
internal static class Esquemas
{
    /// <summary>Cuentas de acceso.</summary>
    public const string Seguridad = "seguridad";

    /// <summary>Modelo académico (no conoce Canvas ni Zoom).</summary>
    public const string Academico = "academico";

    /// <summary>Datos de proveedores externos (hoy, simuladores).</summary>
    public const string Integracion = "integracion";
}

/// <summary>Utilidades comunes de configuración.</summary>
internal static class ConfiguracionComun
{
    /// <summary>Longitud de las columnas de enums guardados como texto.</summary>
    public const int LongitudEnum = 20;

    /// <summary>Expresión SQL de fecha y hora UTC actual para los valores por defecto.</summary>
    public const string AhoraUtcSql = "SYSUTCDATETIME()";

    /// <summary>Intercalación binaria usada en los CHECK de enums (distingue mayúsculas y minúsculas).</summary>
    public const string IntercalacionBinaria = "Latin1_General_100_BIN2";

    /// <summary>
    /// Genera la condición de un CHECK que limita una columna a los nombres EXACTOS de un enum, p. ej.
    /// <c>[Rol] COLLATE Latin1_General_100_BIN2 IN (N'Docente', N'Estudiante') AND DATALENGTH([Rol]) = DATALENGTH(RTRIM([Rol]))</c>.
    /// </summary>
    /// <remarks>
    /// La base usa una intercalación insensible a mayúsculas, por eso se compara con una intercalación binaria.
    /// Además, en SQL Server <c>=</c> e <c>IN</c> ignoran los espacios finales incluso con intercalación binaria;
    /// la comparación de <c>DATALENGTH</c> con y sin <c>RTRIM</c> rechaza esos espacios. Los espacios iniciales
    /// ya los rechaza la comparación binaria. Un NULL (columna opcional) sigue siendo válido, como en cualquier CHECK.
    /// </remarks>
    public static string CheckEnum<TEnum>(string columna)
        where TEnum : struct, Enum
        => CheckValores(columna, Enum.GetNames<TEnum>());

    /// <summary>
    /// Igual que <see cref="CheckEnum{TEnum}"/>, pero con una lista explícita de valores (p. ej. los códigos de
    /// <c>CodigosAnomaliaEvento.Todos</c>, que no coinciden con los nombres del enum).
    /// </summary>
    public static string CheckValores(string columna, IEnumerable<string> valores)
        => $"[{columna}] COLLATE {IntercalacionBinaria} IN ({string.Join(", ", valores.Select(n => $"N'{n}'"))})"
            + $" AND DATALENGTH([{columna}]) = DATALENGTH(RTRIM([{columna}]))";
}
