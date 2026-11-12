using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace AulaCheck.IntegrationTests.Soporte;

/// <summary>Proveedor de logs de prueba: guarda el mensaje, los valores estructurados y la excepción de cada entrada.</summary>
public sealed class CapturaDeLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<EntradaLog> _entradas = new();

    public IReadOnlyCollection<EntradaLog> Entradas => _entradas.ToArray();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _entradas);

    public void Dispose()
    {
    }

    /// <summary>Texto completo (mensaje, valores del estado, ámbitos y excepción) para buscar filtraciones.</summary>
    public sealed record EntradaLog(string Categoria, LogLevel Nivel, int EventoId, string Mensaje, string TextoCompleto, string? EventoNombre = null);

    private sealed class Logger(string categoria, ConcurrentQueue<EntradaLog> destino) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var mensaje = formatter(state, exception);
            var valores = state is IEnumerable<KeyValuePair<string, object?>> pares
                ? string.Join(" | ", pares.Select(p => $"{p.Key}={p.Value}"))
                : Convert.ToString(state, System.Globalization.CultureInfo.InvariantCulture);
            var texto = $"{mensaje} || {valores} || {exception}";
            destino.Enqueue(new EntradaLog(categoria, logLevel, eventId.Id, mensaje, texto, eventId.Name));
        }
    }
}
