namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Cambio efectivo de un campo de una <see cref="SesionClase"/> al reprogramarla. La auditoría lo serializa como
/// <c>{campo:{antes,despues}}</c>. Los valores son tipos simples (texto, fecha UTC, entero, decimal o booleano);
/// nunca contienen datos personales.
/// </summary>
/// <param name="Campo">Nombre del campo en camelCase, igual que en <c>SesionDto</c> (p. ej. <c>inicioProgramadoUtc</c>).</param>
/// <param name="Antes">Valor anterior.</param>
/// <param name="Despues">Valor nuevo.</param>
public sealed record CambioSesion(string Campo, object? Antes, object? Despues);
