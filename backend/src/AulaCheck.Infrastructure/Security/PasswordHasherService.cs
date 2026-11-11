using AulaCheck.Application.Abstractions.Security;
using Microsoft.AspNetCore.Identity;

namespace AulaCheck.Infrastructure.Security;

/// <summary>
/// Implementación de <see cref="IPasswordHasher"/> basada en <see cref="PasswordHasher{TUser}"/> de ASP.NET Core
/// Identity (formato V3: PBKDF2 con HMAC-SHA512, sal aleatoria). No guarda ni registra contraseñas.
/// </summary>
public sealed class PasswordHasherService : IPasswordHasher
{
    // PasswordHasher<TUser> no usa la instancia del usuario; se comparte un objeto vacío.
    private static readonly object SinUsuario = new();

    private readonly PasswordHasher<object> _hasher = new();

    /// <inheritdoc />
    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return _hasher.HashPassword(SinUsuario, password);
    }

    /// <inheritdoc />
    public bool Verify(string hash, string password)
    {
        if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(password))
        {
            return false;
        }

        try
        {
            var result = _hasher.VerifyHashedPassword(SinUsuario, hash, password);
            return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
        }
        catch (FormatException)
        {
            // Hash corrupto o con formato desconocido: se trata como no válido.
            return false;
        }
    }
}
