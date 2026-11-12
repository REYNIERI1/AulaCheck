using System.Collections.Concurrent;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Entities.Seguridad;

namespace AulaCheck.IntegrationTests.Soporte;

/// <summary>
/// <see cref="ISesionesRepository"/> EN MEMORIA sobre los usuarios de <see cref="DatosFalsos"/> (Fase 4). Sustituye al
/// repositorio real en <see cref="FakeApiFactory"/>: sin él, la validación de sesión de cada petición autenticada
/// consultaría AulaCheckDB (en Development) o fallaría sin cadena de conexión (en Production).
/// Cuenta las llamadas, para comprobar qué peticiones consultan la "base", y puede simular una caída (<see cref="Fallo"/>).
/// </summary>
public sealed class SesionesFalsas(DatosFalsos datos) : ISesionesRepository
{
    private readonly Lock _lock = new();
    private int _consultasEstado;
    private int _consultasRevocado;
    private int _revocaciones;
    private int _rotaciones;

    /// <summary>jti revocados → (usuario, expiración).</summary>
    public ConcurrentDictionary<string, TokenRevocado> Revocados { get; } = new(StringComparer.Ordinal);

    /// <summary>Si no es nulo, TODAS las operaciones lanzan esta excepción (simula una caída de la base).</summary>
    public Func<Exception>? Fallo { get; set; }

    /// <summary>Si no es nulo, solo las operaciones de escritura (revocar y rotar) lanzan esta excepción.</summary>
    public Func<Exception>? FalloAlEscribir { get; set; }

    public int ConsultasEstado => Volatile.Read(ref _consultasEstado);

    public int ConsultasRevocado => Volatile.Read(ref _consultasRevocado);

    public int Revocaciones => Volatile.Read(ref _revocaciones);

    public int Rotaciones => Volatile.Read(ref _rotaciones);

    /// <summary>Total de llamadas al repositorio.</summary>
    public int Llamadas => ConsultasEstado + ConsultasRevocado + Revocaciones + Rotaciones;

    /// <summary>Sello actual del usuario (lectura protegida: un Guid no se escribe de forma atómica).</summary>
    public Guid SelloDe(int usuarioId)
    {
        lock (_lock)
        {
            return datos.Buscar(usuarioId).SelloSeguridad;
        }
    }

    public async Task<EstadoSesionUsuario?> ObtenerEstadoSesionAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _consultasEstado);
        LanzarSiFalla(escritura: false);
        var usuario = await datos.ObtenerPorIdAsync(usuarioId, cancellationToken);
        if (usuario is null)
        {
            return null;
        }

        lock (_lock)
        {
            return new EstadoSesionUsuario(usuario.Id, usuario.Activo, usuario.SelloSeguridad);
        }
    }

    public Task<bool> EstaRevocadoAsync(string jti, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _consultasRevocado);
        LanzarSiFalla(escritura: false);
        return Task.FromResult(Revocados.ContainsKey(jti));
    }

    public Task RevocarAsync(TokenRevocado token, DateTime vencidosAntesDeUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        Interlocked.Increment(ref _revocaciones);
        LanzarSiFalla(escritura: true);
        foreach (var vencido in Revocados.Where(r => r.Value.UsuarioId == token.UsuarioId && r.Value.ExpiraEnUtc < vencidosAntesDeUtc))
        {
            Revocados.TryRemove(vencido.Key, out _);
        }

        Revocados.TryAdd(token.Jti, token); // idempotente
        return Task.CompletedTask;
    }

    public async Task<bool> RotarSelloSeguridadAsync(int usuarioId, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _rotaciones);
        LanzarSiFalla(escritura: true);
        var usuario = await datos.ObtenerPorIdAsync(usuarioId, cancellationToken);
        if (usuario is null)
        {
            return false;
        }

        lock (_lock)
        {
            usuario.RotarSelloSeguridad();
        }

        return true;
    }

    /// <summary>Pone a cero los contadores.</summary>
    public void ReiniciarContadores()
    {
        Interlocked.Exchange(ref _consultasEstado, 0);
        Interlocked.Exchange(ref _consultasRevocado, 0);
        Interlocked.Exchange(ref _revocaciones, 0);
        Interlocked.Exchange(ref _rotaciones, 0);
    }

    private void LanzarSiFalla(bool escritura)
    {
        if (Fallo is { } fallo)
        {
            throw fallo();
        }

        if (escritura && FalloAlEscribir is { } falloEscritura)
        {
            throw falloEscritura();
        }
    }
}
