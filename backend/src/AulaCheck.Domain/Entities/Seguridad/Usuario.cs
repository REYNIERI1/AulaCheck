using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Academico;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Seguridad;

/// <summary>
/// Cuenta de acceso a AulaCheck (tabla <c>seguridad.Usuarios</c>).
/// La contraseña se guarda solo como hash; nunca en texto plano.
/// </summary>
public class Usuario : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Usuario()
    {
    }

    /// <summary>Crea un usuario activo.</summary>
    /// <param name="email">Correo de acceso (se normaliza a minúsculas).</param>
    /// <param name="passwordHash">Hash de la contraseña, generado por el servicio de hash.</param>
    /// <param name="nombreCompleto">Nombre para mostrar.</param>
    /// <param name="rol">Rol del usuario.</param>
    /// <param name="creadoEnUtc">Fecha de creación en UTC.</param>
    public Usuario(string email, string passwordHash, string nombreCompleto, RolUsuario rol, DateTime creadoEnUtc)
    {
        Email = Guard.Email(email, nameof(email));
        PasswordHash = Guard.Texto(passwordHash, 512, nameof(passwordHash));
        NombreCompleto = Guard.Texto(nombreCompleto, 150, nameof(nombreCompleto));
        Rol = Guard.Enum(rol, nameof(rol));
        Activo = true;
        CreadoEnUtc = creadoEnUtc;
    }

    /// <summary>Correo de acceso, único.</summary>
    public string Email { get; private set; } = null!;

    /// <summary>Hash de la contraseña (PBKDF2).</summary>
    public string PasswordHash { get; private set; } = null!;

    /// <summary>Nombre completo del usuario.</summary>
    public string NombreCompleto { get; private set; } = null!;

    /// <summary>Rol del usuario.</summary>
    public RolUsuario Rol { get; private set; }

    /// <summary>Indica si el usuario puede iniciar sesión.</summary>
    public bool Activo { get; private set; } = true;

    /// <summary>Fecha de creación en UTC.</summary>
    public DateTime CreadoEnUtc { get; private set; }

    /// <summary>Último inicio de sesión en UTC.</summary>
    public DateTime? UltimoAccesoUtc { get; private set; }

    /// <summary>Perfil de docente asociado, si el usuario es docente.</summary>
    public Docente? Docente { get; private set; }

    /// <summary>Perfil de estudiante asociado, si el usuario es estudiante.</summary>
    public Estudiante? Estudiante { get; private set; }

    /// <summary>Reemplaza el hash de la contraseña.</summary>
    public void CambiarPasswordHash(string passwordHash)
        => PasswordHash = Guard.Texto(passwordHash, 512, nameof(passwordHash));

    /// <summary>Registra un inicio de sesión exitoso.</summary>
    public void RegistrarAcceso(DateTime fechaUtc) => UltimoAccesoUtc = fechaUtc;

    /// <summary>Activa la cuenta.</summary>
    public void Activar() => Activo = true;

    /// <summary>Desactiva la cuenta (no se elimina, para conservar la auditoría).</summary>
    public void Desactivar() => Activo = false;
}
