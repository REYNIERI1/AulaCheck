using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>Perfil académico de un docente (tabla <c>academico.Docentes</c>). Siempre tiene un usuario.</summary>
public class Docente : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Docente()
    {
    }

    /// <summary>Crea el perfil de docente de un usuario (por Id; el rol lo garantiza quien llama).</summary>
    public Docente(int usuarioId, string codigoEmpleado, string? departamento = null)
    {
        UsuarioId = usuarioId;
        CodigoEmpleado = Guard.Texto(codigoEmpleado, 20, nameof(codigoEmpleado));
        Departamento = Guard.TextoOpcional(departamento, 100, nameof(departamento));
    }

    /// <summary>
    /// Crea el perfil de docente de un usuario ya cargado, verificando que su rol sea <see cref="RolUsuario.Docente"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si el usuario no tiene el rol Docente.</exception>
    public Docente(Usuario usuario, string codigoEmpleado, string? departamento = null)
        : this(ValidarUsuario(usuario).Id, codigoEmpleado, departamento)
    {
        Usuario = usuario;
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

    private static Usuario ValidarUsuario(Usuario usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (usuario.Rol != RolUsuario.Docente)
        {
            throw new InvalidOperationException(
                $"Solo un usuario con rol Docente puede tener perfil de docente (rol actual: {usuario.Rol}).");
        }

        return usuario;
    }
}
