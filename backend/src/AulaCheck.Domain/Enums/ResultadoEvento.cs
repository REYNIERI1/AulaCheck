namespace AulaCheck.Domain.Enums;

/// <summary>
/// Resultado de la ingesta de un evento de participante (columna <c>integracion.EventosParticipante.Resultado</c>,
/// persistida como texto: <c>Aceptado</c> o <c>Rechazado</c>).
/// </summary>
public enum ResultadoEvento
{
    /// <summary>El evento se acepta y participa en la construcción de los intervalos.</summary>
    Aceptado = 1,

    /// <summary>El evento se guarda solo por trazabilidad; no modifica las participaciones.</summary>
    Rechazado = 2,
}
