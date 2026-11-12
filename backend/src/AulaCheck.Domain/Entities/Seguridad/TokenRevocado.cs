using AulaCheck.Domain.Common;

namespace AulaCheck.Domain.Entities.Seguridad;

/// <summary>
/// Token de acceso revocado antes de su expiración (tabla <c>seguridad.TokensRevocados</c>). Se identifica por su
/// <c>jti</c> y se conserva solo hasta su <c>exp</c>: después ya no sirve y se puede eliminar.
/// </summary>
public class TokenRevocado : Entity<long>
{
    /// <summary>Longitud máxima del <c>jti</c>.</summary>
    public const int JtiMaxLength = 64;

    /// <summary>Constructor para EF Core.</summary>
    protected TokenRevocado()
    {
    }

    /// <summary>Registra la revocación de un token.</summary>
    /// <param name="jti">Identificador único del token (claim <c>jti</c>), de hasta 64 caracteres.</param>
    /// <param name="usuarioId">Usuario dueño del token (claim <c>sub</c>).</param>
    /// <param name="expiraEnUtc">Expiración del token (claim <c>exp</c>) en UTC.</param>
    /// <param name="revocadoEnUtc">Momento de la revocación en UTC.</param>
    /// <exception cref="ArgumentException">Si el <c>jti</c> falta o es demasiado largo, o el usuario no es positivo.</exception>
    public TokenRevocado(string jti, int usuarioId, DateTime expiraEnUtc, DateTime revocadoEnUtc)
    {
        Jti = Guard.Texto(jti, JtiMaxLength, nameof(jti));
        UsuarioId = Guard.IdPositivo(usuarioId, nameof(usuarioId));
        ExpiraEnUtc = expiraEnUtc;
        RevocadoEnUtc = revocadoEnUtc;
    }

    /// <summary>Identificador único del token revocado (único en la tabla).</summary>
    public string Jti { get; private set; } = null!;

    /// <summary>Usuario dueño del token.</summary>
    public int UsuarioId { get; private set; }

    /// <summary>Expiración del token en UTC; después de ella, el registro ya no es necesario.</summary>
    public DateTime ExpiraEnUtc { get; private set; }

    /// <summary>Momento de la revocación en UTC.</summary>
    public DateTime RevocadoEnUtc { get; private set; }

    /// <summary>Indica si el token ya expiró en el instante <paramref name="ahoraUtc"/> (el registro se puede eliminar).</summary>
    public bool EstaVencido(DateTime ahoraUtc) => ExpiraEnUtc < ahoraUtc;
}
