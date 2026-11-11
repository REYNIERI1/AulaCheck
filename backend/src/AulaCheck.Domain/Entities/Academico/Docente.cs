using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Seguridad;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>Perfil académico de un docente (tabla <c>academico.Docentes</c>). Siempre tiene un usuario.</summary>
public class Docente : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Docente()
    {
    }

    /// <summary>Crea el perfil de docente de un usuario.</summary>
    public Docente(int usuarioId, string codigoEmpleado, string? departamento = null)
    {
        UsuarioId = usuarioId;
        CodigoEmpleado = Guard.Texto(codigoEmpleado, 20, nameof(codigoEmpleado));
        Departamento = Guard.TextoOpcional(departamento, 100, nameof(departamento));
    }

    /// <summary>Usuario asociado (único).</summary>
    public int UsuarioId { get; private set; }

    /// <summary>Código de empleado, único.</summary>
    public string CodigoEmpleado { get; private set; } = null!;

    /// <summary>Departamento académico.</summary>
    public string? Departamento { get; private set; }

    /// <summary>Usuario asociado.</summary>
    public Usuario Usuario { get; private set; } = null!;

    /// <summary>Asignaturas que imparte.</summary>
    public ICollection<Asignatura> Asignaturas { get; private set; } = new List<Asignatura>();
}
