namespace AulaCheck.Domain.Common;

/// <summary>
/// Clase base de todas las entidades del dominio. Toda entidad se identifica por su <see cref="Id"/>.
/// </summary>
public abstract class Entity
{
    /// <summary>Identificador único de la entidad.</summary>
    public int Id { get; protected set; }
}
