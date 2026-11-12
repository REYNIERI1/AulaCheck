using System.Reflection;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Abstractions.Security;
using AulaCheck.Domain.Common;
using AulaCheck.Domain.Entities.Seguridad;
using AulaCheck.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace AulaCheck.UnitTests.Seguridad;

/// <summary>Reloj controlable para las pruebas.</summary>
internal sealed class RelojFalso(DateTimeOffset inicio) : TimeProvider
{
    public DateTimeOffset Ahora { get; set; } = inicio;

    public override DateTimeOffset GetUtcNow() => Ahora;

    public void Avanzar(TimeSpan delta) => Ahora = Ahora.Add(delta);
}

/// <summary>Hash falso, determinista y rápido. Registra cada verificación (hash, contraseña).</summary>
internal sealed class HasherFalso : IPasswordHasher
{
    public const string Prefijo = "FAKE-HASH::";

    public List<(string Hash, string Password)> Verificaciones { get; } = [];

    public int HashesCalculados { get; private set; }

    public string Hash(string password)
    {
        HashesCalculados++;
        return Prefijo + password;
    }

    public bool Verify(string hash, string password)
    {
        Verificaciones.Add((hash, password));
        return string.Equals(hash, Prefijo + password, StringComparison.Ordinal);
    }
}

/// <summary>Repositorio de usuarios en memoria.</summary>
internal sealed class RepositorioUsuariosFalso : IUsuarioRepository
{
    public List<Usuario> Usuarios { get; } = [];

    public List<string> EmailsConsultados { get; } = [];

    public int Guardados { get; private set; }

    public Task<Usuario?> ObtenerPorEmailAsync(string emailNormalizado, CancellationToken cancellationToken = default)
    {
        EmailsConsultados.Add(emailNormalizado);
        return Task.FromResult(Usuarios.SingleOrDefault(u => u.Email == emailNormalizado));
    }

    public Task<Usuario?> ObtenerPorIdAsync(int id, CancellationToken cancellationToken = default)
        => Task.FromResult(Usuarios.SingleOrDefault(u => u.Id == id));

    public Task GuardarCambiosAsync(CancellationToken cancellationToken = default)
    {
        Guardados++;
        return Task.CompletedTask;
    }
}

/// <summary>Perfiles académicos en memoria (por UsuarioId).</summary>
internal sealed class PerfilesFalsos : IPerfilesAcademicos
{
    public Dictionary<int, PerfilDocente> Docentes { get; } = [];

    public Dictionary<int, PerfilEstudiante> Estudiantes { get; } = [];

    public Task<PerfilDocente?> ObtenerDocentePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
        => Task.FromResult(Docentes.GetValueOrDefault(usuarioId));

    public Task<PerfilEstudiante?> ObtenerEstudiantePorUsuarioIdAsync(int usuarioId, CancellationToken cancellationToken = default)
        => Task.FromResult(Estudiantes.GetValueOrDefault(usuarioId));
}

/// <summary>Emisor de tokens falso: registra los datos recibidos.</summary>
internal sealed class TokensFalsos : IJwtTokenService
{
    public List<DatosToken> Emitidos { get; } = [];

    public TokenEmitido CrearToken(DatosToken datos)
    {
        Emitidos.Add(datos);
        return new TokenEmitido($"token-falso-{Emitidos.Count}", new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc), 3600);
    }
}

/// <summary>Logger que guarda los mensajes formateados.</summary>
internal sealed class LoggerCaptura<T> : ILogger<T>
{
    public List<(LogLevel Nivel, EventId Evento, string Mensaje)> Entradas { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Entradas.Add((logLevel, eventId, formatter(state, exception) + (exception is null ? string.Empty : " " + exception)));
}

/// <summary>Utilidades para crear usuarios con Id (el Id lo asigna normalmente la base).</summary>
internal static class UsuariosDePrueba
{
    private static readonly PropertyInfo IdProperty = typeof(Entity<int>).GetProperty(nameof(Entity.Id))!;

    public static Usuario Crear(int id, string email, string password, RolUsuario rol, bool activo = true)
    {
        var usuario = new Usuario(email, HasherFalso.Prefijo + password, $"[QA] Usuario {id}", rol, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        IdProperty.SetValue(usuario, id);
        if (!activo)
        {
            usuario.Desactivar();
        }

        return usuario;
    }
}

/// <summary>Repositorio de sesiones en memoria: registra cada llamada y sus argumentos (Fase 4).</summary>
internal sealed class SesionesRepositorioFalso : ISesionesRepository
{
    public Dictionary<int, EstadoSesionUsuario> Estados { get; } = [];

    public HashSet<string> Revocados { get; } = new(StringComparer.Ordinal);

    public List<int> EstadosConsultados { get; } = [];

    public List<string> JtisConsultados { get; } = [];

    public List<(TokenRevocado Token, DateTime VencidosAntesDeUtc)> Revocaciones { get; } = [];

    public List<int> Rotaciones { get; } = [];

    public Task<EstadoSesionUsuario?> ObtenerEstadoSesionAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        EstadosConsultados.Add(usuarioId);
        return Task.FromResult(Estados.GetValueOrDefault(usuarioId));
    }

    public Task<bool> EstaRevocadoAsync(string jti, CancellationToken cancellationToken = default)
    {
        JtisConsultados.Add(jti);
        return Task.FromResult(Revocados.Contains(jti));
    }

    public Task RevocarAsync(TokenRevocado token, DateTime vencidosAntesDeUtc, CancellationToken cancellationToken = default)
    {
        Revocaciones.Add((token, vencidosAntesDeUtc));
        Revocados.Add(token.Jti);
        return Task.CompletedTask;
    }

    public Task<bool> RotarSelloSeguridadAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        Rotaciones.Add(usuarioId);
        if (!Estados.TryGetValue(usuarioId, out var estado))
        {
            return Task.FromResult(false);
        }

        Estados[usuarioId] = estado with { SelloSeguridad = Guid.NewGuid() };
        return Task.FromResult(true);
    }
}
