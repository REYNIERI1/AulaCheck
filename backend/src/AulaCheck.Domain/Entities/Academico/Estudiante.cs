using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Estudiante (tabla <c>academico.Estudiantes</c>). Puede existir sin usuario, por ejemplo si se importó
/// antes de crear su cuenta.
/// </summary>
public class Estudiante : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Estudiante()
    {
    }

    /// <summary>Crea un estudiante activo (usuario por Id, opcional; el rol lo garantiza quien llama).</summary>
    public Estudiante(string numeroCuenta, string nombreCompleto, string emailInstitucional, int? usuarioId = null)
    {
        NumeroCuenta = Guard.Texto(numeroCuenta, 20, nameof(numeroCuenta));
        NombreCompleto = Guard.Texto(nombreCompleto, 150, nameof(nombreCompleto));
        EmailInstitucional = Guard.Email(emailInstitucional, nameof(emailInstitucional));
        UsuarioId = usuarioId;
        Activo = true;
    }

    /// <summary>
    /// Crea un estudiante activo asociado a un usuario ya cargado, verificando que su rol sea
    /// <see cref="RolUsuario.Estudiante"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si el usuario no tiene el rol Estudiante.</exception>
    public Estudiante(string numeroCuenta, string nombreCompleto, string emailInstitucional, Usuario usuario)
        : this(numeroCuenta, nombreCompleto, emailInstitucional, ValidarUsuario(usuario).Id > 0 ? usuario.Id : null)
    {
        // Si el usuario aún no se ha guardado (Id = 0), EF Core asigna UsuarioId a partir de la navegación.
        Usuario = usuario;
    }

    /// <summary>Usuario asociado (opcional; único cuando existe).</summary>
    public int? UsuarioId { get; private set; }

    /// <summary>Número de cuenta, único.</summary>
    public string NumeroCuenta { get; private set; } = null!;

    /// <summary>Nombre completo.</summary>
    public string NombreCompleto { get; private set; } = null!;

    /// <summary>Correo institucional, único (normalizado a minúsculas).</summary>
    public string EmailInstitucional { get; private set; } = null!;

    /// <summary>Indica si el estudiante está activo.</summary>
    public bool Activo { get; private set; } = true;

    /// <summary>Usuario asociado, si tiene cuenta.</summary>
    public Usuario? Usuario { get; private set; }

    /// <summary>Matrículas del estudiante.</summary>
    public ICollection<Matricula> Matriculas { get; private set; } = new List<Matricula>();

    /// <summary>Intervalos de conexión a sesiones.</summary>
    public ICollection<Participacion> Participaciones { get; private set; } = new List<Participacion>();

    /// <summary>Asistencias consolidadas.</summary>
    public ICollection<Asistencia> Asistencias { get; private set; } = new List<Asistencia>();

    /// <summary>Asocia una cuenta de usuario al estudiante (por Id; el rol lo garantiza quien llama).</summary>
    /// <exception cref="InvalidOperationException">Si ya tiene otro usuario asociado.</exception>
    public void AsociarUsuario(int usuarioId)
    {
        Guard.IdPositivo(usuarioId, nameof(usuarioId));
        if (UsuarioId is not null && UsuarioId != usuarioId)
        {
            throw new InvalidOperationException("El estudiante ya tiene otro usuario asociado.");
        }

        UsuarioId = usuarioId;
    }

    /// <summary>
    /// Asocia una cuenta de usuario ya cargada, verificando que su rol sea <see cref="RolUsuario.Estudiante"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Si el usuario no tiene el rol Estudiante o si el estudiante ya tiene otro usuario asociado.</exception>
    public void AsociarUsuario(Usuario usuario)
    {
        ValidarUsuario(usuario);
        if (usuario.Id > 0)
        {
            AsociarUsuario(usuario.Id);
        }
        else if (UsuarioId is not null || (Usuario is not null && !ReferenceEquals(Usuario, usuario)))
        {
            // Usuario aún sin guardar: solo se admite si el estudiante no tiene otra cuenta.
            throw new InvalidOperationException("El estudiante ya tiene otro usuario asociado.");
        }

        Usuario = usuario;
    }

    /// <summary>Activa al estudiante.</summary>
    public void Activar() => Activo = true;

    /// <summary>Desactiva al estudiante (se conserva su historial).</summary>
    public void Desactivar() => Activo = false;

    private static Usuario ValidarUsuario(Usuario usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (usuario.Rol != RolUsuario.Estudiante)
        {
            throw new InvalidOperationException(
                $"Solo un usuario con rol Estudiante puede asociarse a un estudiante (rol actual: {usuario.Rol}).");
        }

        return usuario;
    }
}
