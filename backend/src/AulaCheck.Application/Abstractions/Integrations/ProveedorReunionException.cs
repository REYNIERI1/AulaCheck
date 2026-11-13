namespace AulaCheck.Application.Abstractions.Integrations;

/// <summary>
/// Error de un proveedor de eventos de reunión (hoy, el simulador <c>ZoomSimulator</c>): escenario inexistente,
/// lectura o formato inválidos, o parámetros fuera de los límites. El mensaje no incluye rutas absolutas ni datos
/// personales (correos ni nombres), porque puede llegar a la respuesta y a los logs.
/// </summary>
/// <remarks>
/// El <see cref="Codigo"/> permite distinguir los casos sin analizar el mensaje. Códigos conocidos:
/// <c>ESCENARIO_NO_ENCONTRADO</c> (404), <c>PARAMETROS_INVALIDOS</c> (400), <c>CONTEXTO_INVALIDO</c> (422),
/// <c>LECTURA_FALLIDA</c> y <c>FORMATO_INVALIDO</c> (500 sin detalles).
/// </remarks>
public sealed class ProveedorReunionException : Exception
{
    /// <summary>Clave de <see cref="Exception.Data"/> con el código (compatibilidad con la primera versión del simulador).</summary>
    public const string ClaveDatosCodigo = "Codigo";

    /// <summary>Escenario inexistente (404).</summary>
    public const string EscenarioNoEncontrado = "ESCENARIO_NO_ENCONTRADO";

    /// <summary>Parámetros del generador fuera de los límites (400).</summary>
    public const string ParametrosInvalidos = "PARAMETROS_INVALIDOS";

    /// <summary>Contexto de reunión inválido (422).</summary>
    public const string ContextoInvalido = "CONTEXTO_INVALIDO";

    /// <summary>Error de lectura de los datos del proveedor (500).</summary>
    public const string LecturaFallida = "LECTURA_FALLIDA";

    /// <summary>Datos del proveedor con formato inválido (500).</summary>
    public const string FormatoInvalido = "FORMATO_INVALIDO";

    /// <summary>Crea la excepción sin mensaje.</summary>
    public ProveedorReunionException()
        : base("Error del proveedor de eventos de reunión.")
    {
    }

    /// <summary>Crea la excepción con un mensaje seguro.</summary>
    public ProveedorReunionException(string message)
        : base(message)
    {
    }

    /// <summary>Crea la excepción con un mensaje seguro y la causa.</summary>
    public ProveedorReunionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Crea la excepción con un código y un mensaje seguro.</summary>
    public ProveedorReunionException(string? codigo, string message)
        : base(message)
    {
        Codigo = codigo;
    }

    /// <summary>Crea la excepción con un código, un mensaje seguro y la causa.</summary>
    public ProveedorReunionException(string? codigo, string message, Exception innerException)
        : base(message, innerException)
    {
        Codigo = codigo;
    }

    /// <summary>Código del error, o <c>null</c>.</summary>
    public string? Codigo { get; }

    /// <summary>
    /// Código efectivo: <see cref="Codigo"/> o, si no se indicó, el de <c>Data["Codigo"]</c> (así lo informa la primera
    /// versión del simulador).
    /// </summary>
    public string? CodigoEfectivo => Codigo ?? Data[ClaveDatosCodigo] as string;
}
