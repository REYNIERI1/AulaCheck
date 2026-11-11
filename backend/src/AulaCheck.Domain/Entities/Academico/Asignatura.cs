using AulaCheck.Domain.Common;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>Asignatura en una sección y un periodo (tabla <c>academico.Asignaturas</c>).</summary>
public class Asignatura : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Asignatura()
    {
    }

    /// <summary>Crea una asignatura activa.</summary>
    public Asignatura(string codigo, string nombre, string seccion, string periodo, int docenteId)
    {
        Codigo = Guard.Texto(codigo, 20, nameof(codigo));
        Nombre = Guard.Texto(nombre, 150, nameof(nombre));
        Seccion = Guard.Texto(seccion, 10, nameof(seccion));
        Periodo = Guard.Texto(periodo, 20, nameof(periodo));
        DocenteId = docenteId;
        Activa = true;
    }

    /// <summary>Código de la asignatura (único junto con sección y periodo).</summary>
    public string Codigo { get; private set; } = null!;

    /// <summary>Nombre de la asignatura.</summary>
    public string Nombre { get; private set; } = null!;

    /// <summary>Sección.</summary>
    public string Seccion { get; private set; } = null!;

    /// <summary>Periodo académico (p. ej. <c>2026-III</c>).</summary>
    public string Periodo { get; private set; } = null!;

    /// <summary>Docente que la imparte.</summary>
    public int DocenteId { get; private set; }

    /// <summary>Indica si la asignatura está activa.</summary>
    public bool Activa { get; private set; } = true;

    /// <summary>Docente que la imparte.</summary>
    public Docente Docente { get; private set; } = null!;

    /// <summary>Matrículas de la asignatura.</summary>
    public ICollection<Matricula> Matriculas { get; private set; } = new List<Matricula>();

    /// <summary>Sesiones de clase programadas.</summary>
    public ICollection<SesionClase> Sesiones { get; private set; } = new List<SesionClase>();

    /// <summary>Activa la asignatura.</summary>
    public void Activar() => Activa = true;

    /// <summary>Desactiva la asignatura (se conserva su historial).</summary>
    public void Desactivar() => Activa = false;
}
