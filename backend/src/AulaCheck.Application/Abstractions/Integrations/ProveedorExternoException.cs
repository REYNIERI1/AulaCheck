namespace AulaCheck.Application.Abstractions.Integrations;

/// <summary>
/// Error de lectura o de formato de un proveedor externo (hoy, un simulador). El mensaje no incluye rutas absolutas
/// ni datos personales, porque puede llegar a la bitácora y a los logs.
/// </summary>
public sealed class ProveedorExternoException : Exception
{
    /// <summary>Crea la excepción sin mensaje.</summary>
    public ProveedorExternoException()
        : base("Error del proveedor externo.")
    {
    }

    /// <summary>Crea la excepción con un mensaje seguro.</summary>
    public ProveedorExternoException(string message)
        : base(message)
    {
    }

    /// <summary>Crea la excepción con un mensaje seguro y la causa.</summary>
    public ProveedorExternoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
