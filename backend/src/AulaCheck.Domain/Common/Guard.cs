namespace AulaCheck.Domain.Common;

/// <summary>Validaciones comunes de las reglas de dominio. Lanzan <see cref="ArgumentException"/> con mensajes en español.</summary>
internal static class Guard
{
    /// <summary>Exige un texto no vacío de longitud máxima <paramref name="maxLength"/>; devuelve el texto sin espacios extremos.</summary>
    public static string Texto(string? value, int maxLength, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"El campo '{paramName}' es obligatorio.", paramName);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"El campo '{paramName}' no puede superar {maxLength} caracteres.", paramName);
        }

        return trimmed;
    }

    /// <summary>Igual que <see cref="Texto"/>, pero admite nulo o vacío (devuelve <c>null</c>).</summary>
    public static string? TextoOpcional(string? value, int maxLength, string paramName)
        => string.IsNullOrWhiteSpace(value) ? null : Texto(value, maxLength, paramName);

    /// <summary>Exige un correo con formato básico (contiene '@'); lo devuelve recortado y en minúsculas.</summary>
    public static string Email(string? value, string paramName)
    {
        var email = Texto(value, 256, paramName);
        var at = email.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at == email.Length - 1)
        {
            throw new ArgumentException($"El campo '{paramName}' no es un correo electrónico válido.", paramName);
        }

        return email.ToLowerInvariant();
    }

    /// <summary>Exige que el valor de un enum esté definido.</summary>
    public static TEnum Enum<TEnum>(TEnum value, string paramName)
        where TEnum : struct, System.Enum
    {
        if (!System.Enum.IsDefined(value))
        {
            throw new ArgumentException($"El valor '{value}' no es válido para '{paramName}'.", paramName);
        }

        return value;
    }

    /// <summary>Exige un decimal dentro del rango [min, max].</summary>
    public static decimal Rango(decimal value, decimal min, decimal max, string paramName)
    {
        if (value < min || value > max)
        {
            throw new ArgumentException($"El campo '{paramName}' debe estar entre {min} y {max}.", paramName);
        }

        return value;
    }

    /// <summary>Exige un decimal con a lo sumo <paramref name="decimales"/> cifras decimales significativas.</summary>
    public static decimal MaxDecimales(decimal value, int decimales, string paramName)
    {
        if (decimal.Round(value, decimales) != value)
        {
            throw new ArgumentException($"El campo '{paramName}' admite a lo sumo {decimales} decimales.", paramName);
        }

        return value;
    }

    /// <summary>Exige un entero dentro del rango [min, max].</summary>
    public static int Rango(int value, int min, int max, string paramName)
    {
        if (value < min || value > max)
        {
            throw new ArgumentException($"El campo '{paramName}' debe estar entre {min} y {max}.", paramName);
        }

        return value;
    }

    /// <summary>Exige un identificador positivo.</summary>
    public static int IdPositivo(int value, string paramName)
    {
        if (value <= 0)
        {
            throw new ArgumentException($"El identificador '{paramName}' debe ser mayor que cero.", paramName);
        }

        return value;
    }
}
