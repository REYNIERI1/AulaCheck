namespace AulaCheck.Application.Abstractions.Security;

/// <summary>
/// Genera y verifica hashes de contraseñas. Las contraseñas nunca se guardan ni se registran en texto plano.
/// </summary>
public interface IPasswordHasher
{
    /// <summary>Calcula el hash de una contraseña (incluye sal aleatoria).</summary>
    /// <param name="password">Contraseña en texto plano.</param>
    /// <returns>Hash listo para guardar en <c>Usuarios.PasswordHash</c>.</returns>
    string Hash(string password);

    /// <summary>Verifica si una contraseña corresponde a un hash guardado.</summary>
    /// <param name="hash">Hash guardado.</param>
    /// <param name="password">Contraseña en texto plano a verificar.</param>
    /// <returns><c>true</c> si coinciden.</returns>
    bool Verify(string hash, string password);
}
