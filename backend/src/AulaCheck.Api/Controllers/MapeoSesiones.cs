using System.Text.Json;
using AulaCheck.Api.Contracts;
using AulaCheck.Application.Abstractions.Persistence;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Api.Controllers;

/// <summary>Conversión de los resultados de la Fase 6 a los contratos de la API.</summary>
internal static class MapeoSesiones
{
    /// <summary>Roles que leen sesiones (cada uno con su alcance).</summary>
    public const string RolesLectura =
        nameof(RolUsuario.Administrador) + "," + nameof(RolUsuario.Docente) + "," + nameof(RolUsuario.Estudiante);

    /// <summary>Roles que escriben sesiones y leen su auditoría y los parámetros (el Docente, solo las suyas).</summary>
    public const string RolesGestion = nameof(RolUsuario.Administrador) + "," + nameof(RolUsuario.Docente);

    /// <summary>Rol de la auditoría global y del cambio de parámetros.</summary>
    public const string RolAdministrador = nameof(RolUsuario.Administrador);

    /// <summary>Nombre de la ruta de <c>GET /api/sesiones/{id}</c> (para la cabecera <c>Location</c>).</summary>
    public const string RutaObtenerSesion = "ObtenerSesion";

    /// <summary>Patrón de <c>?estado=</c> (distingue mayúsculas).</summary>
    public const string PatronEstado = "^(Programada|EnCurso|Finalizada|Procesada|Cancelada)$";

    /// <summary>Patrón de <c>?accion=</c> (distingue mayúsculas).</summary>
    public const string PatronAccion = "^(Creada|Modificada|Iniciada|Finalizada|Cancelada|ParticipanteVinculado|AsistenciaProcesada|AsistenciaRecalculada)$";

    public static SesionResponse Mapear(SesionDetalle s)
        => new(
            s.Id,
            new AsignaturaSesionResponse(s.Asignatura.Id, s.Asignatura.Codigo, s.Asignatura.Nombre, s.Asignatura.Seccion, s.Asignatura.Periodo),
            s.Titulo,
            s.InicioProgramadoUtc,
            s.FinProgramadoUtc,
            s.InicioRealUtc,
            s.FinRealUtc,
            s.Estado.ToString(),
            s.ToleranciaMinutos,
            s.PorcentajeMinimo,
            s.ParametrosPersonalizados,
            s.SerieId);

    public static AuditoriaSesionResponse Mapear(AuditoriaSesionDetalle a)
        => new(
            a.Id,
            a.SesionId,
            a.Accion.ToString(),
            new UsuarioAuditoriaResponse(a.Usuario.Id, a.Usuario.NombreCompleto, a.Usuario.Rol),
            a.FechaUtc,
            Detalle(a.Detalle));

    /// <summary>El detalle se guarda como texto JSON; se publica como objeto. Un texto no válido se omite (<c>null</c>).</summary>
    private static JsonElement? Detalle(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(json);
            return documento.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
