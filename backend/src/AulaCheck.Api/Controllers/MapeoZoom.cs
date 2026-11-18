using AulaCheck.Api.Contracts;
using AulaCheck.Application.Abstractions.Integrations;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Application.Zoom;
using AulaCheck.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace AulaCheck.Api.Controllers;

/// <summary>Conversión de los resultados de la Fase 7 a los contratos de la API.</summary>
internal static class MapeoZoom
{
    /// <summary>Código de la extensión del 500 del simulador.</summary>
    public const string CodigoErrorSimulador = "ERROR_SIMULADOR";

    /// <summary>Modo pedido (ya validado por patrón); <c>Escalado</c> si se omite.</summary>
    public static ModoTiempo Modo(string? modo) => modo == nameof(ModoTiempo.Real) ? ModoTiempo.Real : ModoTiempo.Escalado;

    /// <summary>Tipo de evento (ya validado por patrón).</summary>
    public static TipoEventoReunion Tipo(string tipo) => Enum.Parse<TipoEventoReunion>(tipo);

    public static ReunionResponse Mapear(ReunionResumen r)
        => new(r.Id, r.SesionId, r.Proveedor, r.IdReunionExterna, r.CreadaEnUtc, r.Eventos, Simulada: !string.Equals(r.Proveedor, AulaCheck.Application.Jitsi.JitsiOptions.Proveedor, StringComparison.Ordinal));

    public static IngestaResultadoResponse Mapear(ResultadoIngesta r)
        => new(
            r.SesionId,
            r.ReunionId,
            r.Recibidos,
            r.Nuevos,
            r.Duplicados,
            r.Aceptados,
            r.Rechazados,
            r.Anomalias.Select(a => new AnomaliaResponse(a.Codigo, a.IdParticipante, a.OcurridoEnUtc)).ToList(),
            new ResumenParticipacionesResponse(r.Participaciones.Creadas, r.Participaciones.Actualizadas, r.Participaciones.Eliminadas, r.Participaciones.SinCambios),
            r.NoIdentificados,
            r.ParticipantesOmitidos);

    public static ParticipacionEstudianteResponse Mapear(ParticipacionEstudiante p)
        => new(
            p.EstudianteId,
            p.NumeroCuenta,
            p.NombreCompleto,
            p.Intervalos.Select(i => new IntervaloResponse(i.Id, i.EntradaUtc, i.SalidaUtc)).ToList(),
            p.Reconexiones,
            p.MinutosConectadoBruto);

    public static ParticipanteNoIdentificadoResponse Mapear(ParticipanteNoIdentificado p)
        => new(p.IdParticipanteExterno, p.NombreMostrado, p.Email, p.Eventos, p.PrimerEventoUtc);

    public static EventoLineaTiempoResponse Mapear(EventoLectura e)
        => new(
            e.Id,
            e.OcurridoEnUtc,
            e.RecibidoEnUtc,
            e.Tipo.ToString(),
            e.IdParticipanteExterno,
            e.NombreMostrado,
            e.EstudianteId,
            e.Resultado.ToString(),
            e.Anomalia is { } anomalia ? CodigosAnomaliaEvento.ACodigo(anomalia) : null);

    /// <summary>500 genérico del simulador (sin rutas, mensajes internos ni datos personales).</summary>
    public static ObjectResult ErrorSimulador(ControllerBase controller)
    {
        var respuesta = controller.Problem(
            detail: "El simulador de Zoom no pudo leer o generar sus datos. Revise la configuración del simulador.",
            statusCode: StatusCodes.Status500InternalServerError);
        if (respuesta.Value is ProblemDetails problema)
        {
            problema.Extensions["codigo"] = CodigoErrorSimulador;
        }

        return respuesta;
    }
}
