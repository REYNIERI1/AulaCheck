namespace AulaCheck.Domain.Enums;

/// <summary>Tipo de entidad académica que se vincula con un identificador de un proveedor externo.</summary>
public enum TipoEntidadExterna
{
    /// <summary>Un docente.</summary>
    Docente = 1,

    /// <summary>Un estudiante.</summary>
    Estudiante = 2,

    /// <summary>Una asignatura.</summary>
    Asignatura = 3,

    /// <summary>Una matrícula.</summary>
    Matricula = 4,

    /// <summary>Una sesión de clase.</summary>
    SesionClase = 5,
}
