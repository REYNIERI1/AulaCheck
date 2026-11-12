using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Common;

namespace AulaCheck.Application.Integraciones;

/// <summary>
/// Consulta de la bitácora de sincronizaciones académicas (tipo <c>Academica</c>). No depende del proveedor, así que
/// la consulta funciona aunque el proveedor no esté disponible.
/// </summary>
public sealed class ConsultaSincronizacionesService(IBitacoraSincronizaciones bitacora)
{
    /// <summary>Mensaje del 404.</summary>
    public const string MensajeNoEncontrada = "La sincronización no existe.";

    /// <summary>Listado paginado, de la más reciente a la más antigua.</summary>
    public async Task<Pagina<SincronizacionDetalle>> ListarAsync(int numeroPagina, int tamano, CancellationToken cancellationToken = default)
    {
        var pagina = await bitacora.ListarAsync(SincronizacionCanvasService.TipoAcademica, numeroPagina, tamano, cancellationToken);
        return new Pagina<SincronizacionDetalle>(pagina.Items.Select(Mapear).ToList(), pagina.Total, pagina.NumeroPagina, pagina.Tamano);
    }

    /// <summary>Una ejecución, o 404 si no existe.</summary>
    public async Task<Resultado<SincronizacionDetalle>> ObtenerAsync(int id, CancellationToken cancellationToken = default)
    {
        var registro = id > 0 ? await bitacora.ObtenerAsync(id, SincronizacionCanvasService.TipoAcademica, cancellationToken) : null;
        return registro is null
            ? Resultado<SincronizacionDetalle>.NoEncontrado(MensajeNoEncontrada)
            : Resultado<SincronizacionDetalle>.Ok(Mapear(registro));
    }

    /// <summary>Interpreta el detalle JSON de la bitácora.</summary>
    public static SincronizacionDetalle Mapear(RegistroSincronizacion registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        var detalle = DetalleSincronizacionJson.Leer(registro.Detalle);
        return new SincronizacionDetalle(
            registro.Id,
            registro.Proveedor,
            registro.Tipo,
            detalle.Periodo,
            DateTime.SpecifyKind(registro.InicioUtc, DateTimeKind.Utc),
            registro.FinUtc is { } fin ? DateTime.SpecifyKind(fin, DateTimeKind.Utc) : null,
            registro.Resultado,
            detalle.Resumen,
            detalle.Errores,
            detalle.Advertencias);
    }
}
