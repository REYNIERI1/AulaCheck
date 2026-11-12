namespace AulaCheck.Application.Common;

/// <summary>Desenlace de un caso de uso. La API lo traduce a un código HTTP.</summary>
public enum TipoResultado
{
    /// <summary>Operación correcta sobre un recurso existente (200 o 204).</summary>
    Ok = 1,

    /// <summary>Se creó un recurso nuevo (201).</summary>
    Creado = 2,

    /// <summary>El recurso no existe o el solicitante no puede verlo (404).</summary>
    NoEncontrado = 3,

    /// <summary>Conflicto por duplicado o por dependencias (409).</summary>
    Conflicto = 4,

    /// <summary>La petición es válida, pero infringe una regla de negocio (422).</summary>
    NoProcesable = 5,

    /// <summary>Datos no válidos según el dominio (400 con errores por propiedad).</summary>
    Validacion = 6,
}

/// <summary>
/// Resultado tipado de un caso de uso, sin excepciones para el flujo normal. Si no es correcto, <see cref="Detalle"/>
/// explica el motivo en español; con <see cref="TipoResultado.Validacion"/>, <see cref="Errores"/> lleva los
/// mensajes por propiedad.
/// </summary>
/// <typeparam name="T">Tipo del valor devuelto cuando la operación es correcta.</typeparam>
public sealed class Resultado<T>
{
    private static readonly IReadOnlyDictionary<string, string[]> SinErrores = new Dictionary<string, string[]>();

    private Resultado(TipoResultado tipo, T? valor, string? detalle, IReadOnlyDictionary<string, string[]>? errores)
    {
        Tipo = tipo;
        Valor = valor;
        Detalle = detalle;
        Errores = errores ?? SinErrores;
    }

    /// <summary>Desenlace.</summary>
    public TipoResultado Tipo { get; }

    /// <summary>Valor, solo cuando <see cref="EsCorrecto"/>.</summary>
    public T? Valor { get; }

    /// <summary>Mensaje para el usuario (en español) cuando no es correcto.</summary>
    public string? Detalle { get; }

    /// <summary>Errores de validación por propiedad (vacío si no es <see cref="TipoResultado.Validacion"/>).</summary>
    public IReadOnlyDictionary<string, string[]> Errores { get; }

    /// <summary>Indica si la operación fue correcta (<see cref="TipoResultado.Ok"/> o <see cref="TipoResultado.Creado"/>).</summary>
    public bool EsCorrecto => Tipo is TipoResultado.Ok or TipoResultado.Creado;

    /// <summary>Operación correcta.</summary>
    public static Resultado<T> Ok(T valor) => new(TipoResultado.Ok, valor, null, null);

    /// <summary>Recurso creado.</summary>
    public static Resultado<T> Creado(T valor) => new(TipoResultado.Creado, valor, null, null);

    /// <summary>Recurso inexistente (o no visible para el solicitante).</summary>
    public static Resultado<T> NoEncontrado(string detalle) => new(TipoResultado.NoEncontrado, default, detalle, null);

    /// <summary>Conflicto (duplicado o dependencias).</summary>
    public static Resultado<T> Conflicto(string detalle) => new(TipoResultado.Conflicto, default, detalle, null);

    /// <summary>Regla de negocio infringida.</summary>
    public static Resultado<T> NoProcesable(string detalle) => new(TipoResultado.NoProcesable, default, detalle, null);

    /// <summary>Datos no válidos (errores por propiedad).</summary>
    public static Resultado<T> Validacion(IReadOnlyDictionary<string, string[]> errores)
        => new(TipoResultado.Validacion, default, "Uno o más datos no son válidos.", errores);

    /// <summary>Datos no válidos a partir de la excepción de una regla del dominio.</summary>
    public static Resultado<T> Validacion(ArgumentException ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return Validacion(new Dictionary<string, string[]>
        {
            [NombrePropiedad(ex.ParamName)] = [QuitarSufijoDeParametro(ex.Message)],
        });
    }

    /// <summary>Copia un resultado no correcto con otro tipo de valor.</summary>
    public Resultado<TOtro> Como<TOtro>()
        => EsCorrecto
            ? throw new InvalidOperationException("Solo se pueden convertir los resultados no correctos.")
            : new Resultado<TOtro>(Tipo, default, Detalle, Errores);

    /// <summary>"codigo" → "Codigo": las claves de error son los nombres de las propiedades de la petición.</summary>
    private static string NombrePropiedad(string? parametro)
        => string.IsNullOrEmpty(parametro) ? string.Empty : char.ToUpperInvariant(parametro[0]) + parametro[1..];

    /// <summary>Quita el sufijo " (Parameter 'x')" que .NET agrega al mensaje de <see cref="ArgumentException"/>.</summary>
    private static string QuitarSufijoDeParametro(string mensaje)
    {
        var indice = mensaje.IndexOf(" (Parameter '", StringComparison.Ordinal);
        return indice > 0 ? mensaje[..indice] : mensaje;
    }
}
