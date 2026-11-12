using System.ComponentModel.DataAnnotations;

namespace AulaCheck.Api.Contracts;

// Ninguno de estos records contiene datos personales: las incidencias solo llevan el identificador externo del
// simulador y textos genéricos (criterio D-B1), así que su ToString() generado es seguro.

/// <summary>Cuerpo de <c>POST /api/integraciones/canvas/sincronizaciones</c>.</summary>
public sealed record SincronizacionRequest
{
    /// <summary>Periodo académico (máx. 20), p. ej. <c>2026-III</c>.</summary>
    [Required(ErrorMessage = "El periodo es obligatorio.")]
    [MaxLength(20, ErrorMessage = "El periodo no puede superar 20 caracteres.")]
    public string? Periodo { get; init; }
}

/// <summary>Contadores de cursos o de estudiantes.</summary>
public sealed record ContadoresEntidadResponse(int Creados, int Vinculados, int SinCambios, int Omitidos);

/// <summary>Contadores de matrículas.</summary>
public sealed record ContadoresMatriculasResponse(int Creadas, int Reactivadas, int Retiradas, int SinCambios, int Omitidas);

/// <summary>Resumen de una sincronización.</summary>
public sealed record ResumenSincronizacionResponse(
    ContadoresEntidadResponse Cursos,
    ContadoresEntidadResponse Estudiantes,
    ContadoresMatriculasResponse Matriculas);

/// <summary>Error o advertencia: <c>{ codigo, entidad, idExterno, detalle }</c>. Nunca incluye correos ni números de cuenta.</summary>
public sealed record IncidenciaSincronizacionResponse(string Codigo, string Entidad, string? IdExterno, string Detalle);

/// <summary>
/// <c>SincronizacionDto</c>. <c>Tipo</c>: <c>Academica</c>. <c>Resultado</c>: <c>EnCurso</c>, <c>Exitosa</c> o
/// <c>Fallida</c>. Los datos provienen de un SIMULADOR de Canvas: no hay integración real.
/// </summary>
public sealed record SincronizacionResponse(
    int Id,
    string Proveedor,
    string Tipo,
    string? Periodo,
    DateTime InicioUtc,
    DateTime? FinUtc,
    string Resultado,
    ResumenSincronizacionResponse Resumen,
    IReadOnlyList<IncidenciaSincronizacionResponse> Errores,
    IReadOnlyList<IncidenciaSincronizacionResponse> Advertencias);
