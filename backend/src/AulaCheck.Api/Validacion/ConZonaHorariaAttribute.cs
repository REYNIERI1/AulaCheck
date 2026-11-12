using System.ComponentModel.DataAnnotations;

namespace AulaCheck.Api.Validacion;

/// <summary>
/// Exige que un instante (<see cref="DateTime"/>) se haya recibido con zona: <c>Z</c> o un desfase (Fase 6). Sin
/// zona → 400. Un valor nulo es válido (la obligatoriedad la decide <see cref="RequiredAttribute"/>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>En el cuerpo JSON (System.Text.Json), <c>Z</c> produce <c>Kind = Utc</c>, un desfase produce
/// <c>Kind = Local</c> (ya convertido a la hora local) y la ausencia de zona, <c>Kind = Unspecified</c>.</item>
/// <item>En la consulta, el enlace de modelos de ASP.NET Core usa <c>DateTimeStyles.AdjustToUniversal</c>: con
/// zona produce <c>Kind = Utc</c>; sin zona, <c>Kind = Unspecified</c>.</item>
/// </list>
/// Por eso basta con rechazar <c>Kind = Unspecified</c>. Para usar el valor, convertirlo con <see cref="AUtc(DateTime)"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.Field)]
public sealed class ConZonaHorariaAttribute : ValidationAttribute
{
    /// <summary>Mensaje del error.</summary>
    public const string Mensaje = "La fecha debe incluir la zona horaria (Z o un desfase, p. ej. 2026-11-16T19:00:00Z).";

    /// <summary>Crea el atributo con el mensaje en español.</summary>
    public ConZonaHorariaAttribute()
        : base(Mensaje)
    {
    }

    /// <inheritdoc />
    public override bool IsValid(object? value)
        => value is not DateTime fecha || fecha.Kind != DateTimeKind.Unspecified;

    /// <summary>Convierte un instante validado a UTC (<c>Kind = Utc</c>).</summary>
    public static DateTime AUtc(DateTime fecha) => fecha.Kind == DateTimeKind.Utc ? fecha : fecha.ToUniversalTime();

    /// <summary>Igual que <see cref="AUtc(DateTime)"/> para valores opcionales.</summary>
    public static DateTime? AUtc(DateTime? fecha) => fecha is { } f ? AUtc(f) : null;
}
