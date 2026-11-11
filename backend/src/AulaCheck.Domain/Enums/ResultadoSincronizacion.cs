namespace AulaCheck.Domain.Enums;

/// <summary>Resultado de una sincronización con un proveedor externo (hoy, un simulador).</summary>
public enum ResultadoSincronizacion
{
    /// <summary>La sincronización todavía se está ejecutando.</summary>
    EnCurso = 1,

    /// <summary>La sincronización terminó correctamente.</summary>
    Exitosa = 2,

    /// <summary>La sincronización terminó con error.</summary>
    Fallida = 3,
}
