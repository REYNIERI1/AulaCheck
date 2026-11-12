using AulaCheck.Domain.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Seguridad;

/// <summary>
/// Cuenta de acceso a AulaCheck (tabla <c>seguridad.Usuarios</c>).
/// La contraseña se guarda solo como hash; nunca en texto plano.
/// </summary>
/// <remarks>
/// No tiene navegaciones hacia <c>Docente</c> ni <c>Estudiante</c>: la relación es N:1 desde esas entidades
/// (con índice único en <c>UsuarioId</c>), y los perfiles se consultan por <c>UsuarioId</c>.
/// </remarks>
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
        SelloSeguridad = Guid.NewGuid();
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

    /// <summary>Contraseñas incorrectas consecutivas desde el último acceso exitoso (o desde el último bloqueo).</summary>
    public int IntentosFallidosConsecutivos { get; private set; }

    /// <summary>Momento (UTC) hasta el que la cuenta está bloqueada; <c>null</c> si no hay bloqueo.</summary>
    public DateTime? BloqueadoHastaUtc { get; private set; }

    /// <summary>
    /// Sello de seguridad. Se incluye en cada token (claim <c>sst</c>); al rotarlo, todos los tokens emitidos
    /// con el sello anterior dejan de ser válidos ("cerrar todas las sesiones").
    /// </summary>
    public Guid SelloSeguridad { get; private set; }

    /// <summary>Genera un sello de seguridad nuevo: invalida todos los tokens emitidos con el anterior.</summary>
    public void RotarSelloSeguridad() => SelloSeguridad = Guid.NewGuid();

    /// <summary>Reemplaza el hash de la contraseña.</summary>
    public void CambiarPasswordHash(string passwordHash)
        => PasswordHash = Guard.Texto(passwordHash, 512, nameof(passwordHash));

    /// <summary>Indica si la cuenta está bloqueada temporalmente en el instante <paramref name="ahoraUtc"/>.</summary>
    public bool EstaBloqueado(DateTime ahoraUtc)
        => BloqueadoHastaUtc is { } hasta && hasta > ahoraUtc;

    /// <summary>
    /// Registra una contraseña incorrecta. Al llegar a <paramref name="maxIntentos"/> intentos consecutivos,
    /// bloquea la cuenta durante <paramref name="duracionBloqueo"/> y reinicia el contador.
    /// </summary>
    /// <returns><c>true</c> si este intento provocó el bloqueo de la cuenta.</returns>
    /// <exception cref="ArgumentException">Si <paramref name="maxIntentos"/> o <paramref name="duracionBloqueo"/> no son positivos.</exception>
    public bool RegistrarIntentoFallido(DateTime ahoraUtc, int maxIntentos, TimeSpan duracionBloqueo)
    {
        if (maxIntentos <= 0)
        {
            throw new ArgumentException("El número máximo de intentos debe ser mayor que cero.", nameof(maxIntentos));
        }

        if (duracionBloqueo <= TimeSpan.Zero)
        {
            throw new ArgumentException("La duración del bloqueo debe ser mayor que cero.", nameof(duracionBloqueo));
        }

        // Un bloqueo ya vencido no cuenta: se limpia antes de contar el nuevo intento.
        if (BloqueadoHastaUtc is { } hasta && hasta <= ahoraUtc)
        {
            BloqueadoHastaUtc = null;
        }

        IntentosFallidosConsecutivos++;
        if (IntentosFallidosConsecutivos < maxIntentos)
        {
            return false;
        }

        BloqueadoHastaUtc = ahoraUtc.Add(duracionBloqueo);
        IntentosFallidosConsecutivos = 0;
        return true;
    }

    /// <summary>Registra un inicio de sesión exitoso: reinicia el contador, limpia el bloqueo y actualiza el último acceso.</summary>
    public void RegistrarAccesoExitoso(DateTime ahoraUtc)
    {
        IntentosFallidosConsecutivos = 0;
        BloqueadoHastaUtc = null;
        UltimoAccesoUtc = ahoraUtc;
    }

    /// <summary>Activa la cuenta.</summary>
    public void Activar() => Activo = true;

    /// <summary>Desactiva la cuenta (no se elimina, para conservar la auditoría).</summary>
    public void Desactivar() => Activo = false;
}
