using AulaCheck.Domain.Common;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>Asignatura en una sección y un periodo (tabla <c>academico.Asignaturas</c>).</summary>
public class Asignatura : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Asignatura()
    {
    }

    /// <summary>Crea una asignatura activa. La existencia del docente la comprueba quien llama.</summary>
    /// <exception cref="ArgumentException">Si un texto falta o es demasiado largo, o el docente no es positivo.</exception>
    public Asignatura(string codigo, string nombre, string seccion, string periodo, int docenteId)
    {
        Codigo = Guard.Texto(codigo, 20, nameof(codigo));
        Nombre = Guard.Texto(nombre, 150, nameof(nombre));
        Seccion = Guard.Texto(seccion, 10, nameof(seccion));
        Periodo = Guard.Texto(periodo, 20, nameof(periodo));
        DocenteId = Guard.IdPositivo(docenteId, nameof(docenteId));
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

    /// <summary>
    /// Actualiza los datos de la asignatura. Los textos se recortan; el estado (<see cref="Activa"/>) no cambia.
    /// La existencia del docente y la unicidad de código + sección + periodo las comprueba quien llama.
    /// </summary>
    /// <exception cref="ArgumentException">Si un texto falta o es demasiado largo, o el docente no es positivo.</exception>
    public void Actualizar(string codigo, string nombre, string seccion, string periodo, int docenteId)
    {
        // Se validan todos los valores antes de asignar ninguno: si uno falla, la entidad no queda a medias.
        var codigoValidado = Guard.Texto(codigo, 20, nameof(codigo));
        var nombreValidado = Guard.Texto(nombre, 150, nameof(nombre));
        var seccionValidada = Guard.Texto(seccion, 10, nameof(seccion));
        var periodoValidado = Guard.Texto(periodo, 20, nameof(periodo));
        var docenteValidado = Guard.IdPositivo(docenteId, nameof(docenteId));

        Codigo = codigoValidado;
        Nombre = nombreValidado;
        Seccion = seccionValidada;
        Periodo = periodoValidado;
        DocenteId = docenteValidado;
    }

    /// <summary>Activa la asignatura.</summary>
    public void Activar() => Activa = true;

    /// <summary>Desactiva la asignatura (se conserva su historial).</summary>
    public void Desactivar() => Activa = false;

    /// <summary>Activa o desactiva la asignatura. Es idempotente.</summary>
    public void CambiarEstado(bool activa) => Activa = activa;

    /// <summary>
    /// Indica si se pueden matricular estudiantes (o reactivar matrículas): solo en una asignatura activa.
    /// </summary>
    public bool AdmiteMatriculas => Activa;
}
