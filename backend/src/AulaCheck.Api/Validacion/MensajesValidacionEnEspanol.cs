using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace AulaCheck.Api.Validacion;

/// <summary>
/// Mensajes de los errores 400 en español y sin detalles internos (defecto D-B2): los mensajes del enlace de modelos
/// se traducen, y los errores de deserialización JSON ya no exponen el mensaje de la excepción ni los tipos .NET.
/// Las claves de <c>errors</c> siguen siendo las de ASP.NET Core (nombres de propiedad, parámetro o ruta JSON).
/// </summary>
internal static class MensajesValidacionEnEspanol
{
    /// <summary>Mensaje genérico de un valor que no se pudo leer (p. ej. JSON mal formado o de otro tipo).</summary>
    public const string ValorNoValido = "El valor del campo no es válido.";

    /// <summary>Mensaje de una petición sin cuerpo cuando el cuerpo es obligatorio.</summary>
    public const string CuerpoRequerido = "El cuerpo de la petición es obligatorio.";

    /// <summary>Configura MVC: mensajes del enlace de modelos, sin el "Required" implícito en inglés y sin mensajes internos del JSON.</summary>
    public static IMvcBuilder AddMensajesEnEspanol(this IMvcBuilder mvc)
    {
        ArgumentNullException.ThrowIfNull(mvc);

        mvc.AddMvcOptions(options =>
        {
            Traducir(options.ModelBindingMessageProvider);

            // Sin el [Required] implícito de los tipos de referencia no anulables ("The request field is required."):
            // las peticiones declaran sus campos como anulables con [Required] y mensaje en español, y un cuerpo
            // vacío lo rechaza el enlace del cuerpo con CuerpoRequerido.
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        });

        // El mensaje de JsonException (con rutas y tipos .NET) no llega al cliente.
        mvc.AddJsonOptions(options => options.AllowInputFormatterExceptionMessages = false);

        mvc.Services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = context =>
            {
                ReemplazarErroresSinMensaje(context.ModelState);
                var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
                var problem = factory.CreateValidationProblemDetails(context.HttpContext, context.ModelState);
                var result = new BadRequestObjectResult(problem);
                result.ContentTypes.Add("application/problem+json");
                result.ContentTypes.Add("application/problem+xml");
                return result;
            });

        return mvc;
    }

    /// <summary>Traduce todos los mensajes del proveedor de mensajes del enlace de modelos.</summary>
    private static void Traducir(DefaultModelBindingMessageProvider p)
    {
        p.SetMissingBindRequiredValueAccessor(campo => $"Falta un valor para el campo '{campo}'.");
        p.SetMissingKeyOrValueAccessor(() => "Se requiere un valor.");
        p.SetMissingRequestBodyRequiredValueAccessor(() => CuerpoRequerido);
        p.SetValueMustNotBeNullAccessor(valor => $"El valor '{valor}' no es válido.");
        p.SetAttemptedValueIsInvalidAccessor((valor, campo) => $"El valor '{valor}' no es válido para el campo '{campo}'.");
        p.SetNonPropertyAttemptedValueIsInvalidAccessor(valor => $"El valor '{valor}' no es válido.");
        p.SetUnknownValueIsInvalidAccessor(campo => $"El valor indicado no es válido para el campo '{campo}'.");
        p.SetNonPropertyUnknownValueIsInvalidAccessor(() => ValorNoValido);
        p.SetValueIsInvalidAccessor(valor => $"El valor '{valor}' no es válido.");
        p.SetValueMustBeANumberAccessor(campo => $"El campo '{campo}' debe ser un número.");
        p.SetNonPropertyValueMustBeANumberAccessor(() => "El campo debe ser un número.");
    }

    /// <summary>
    /// Los errores que solo traen una excepción (p. ej. la <c>JsonException</c> del formateador, con
    /// <c>AllowInputFormatterExceptionMessages = false</c>) no tienen mensaje y ASP.NET Core mostraría
    /// "The input was not valid.": se sustituyen por <see cref="ValorNoValido"/>, sin la excepción.
    /// </summary>
    private static void ReemplazarErroresSinMensaje(Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelState)
    {
        foreach (var entrada in modelState.Values)
        {
            var errores = entrada.Errors;
            for (var i = 0; i < errores.Count; i++)
            {
                if (string.IsNullOrEmpty(errores[i].ErrorMessage))
                {
                    errores[i] = new Microsoft.AspNetCore.Mvc.ModelBinding.ModelError(ValorNoValido);
                }
            }
        }
    }
}
