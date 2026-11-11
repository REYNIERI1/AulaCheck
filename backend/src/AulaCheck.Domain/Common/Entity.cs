namespace AulaCheck.Domain.Common;

/// <summary>
/// Clase base genérica de las entidades del dominio. Toda entidad se identifica por su <see cref="Id"/>,
/// cuyo tipo lo define <typeparamref name="TId"/> (p. ej. <see cref="long"/> en tablas de alto volumen).
/// </summary>
/// <typeparam name="TId">Tipo del identificador (int, long…).</typeparam>
public abstract class Entity<TId>
    where TId : struct, IEquatable<TId>
{
    /// <summary>Identificador único de la entidad (lo asigna la base de datos).</summary>
    public TId Id { get; protected set; }
}

/// <summary>
/// Clase base de las entidades con identificador <see cref="int"/>, el caso general del modelo.
/// </summary>
public abstract class Entity : Entity<int>
{
}
