using AulaCheck.Domain.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Integracion;

/// <summary>
/// Bitácora de una sincronización con un proveedor externo (tabla <c>integracion.Sincronizaciones</c>).
/// Hoy los proveedores son simuladores (<c>CanvasSimulator</c>, <c>ZoomSimulator</c>); no hay integración real.
/// </summary>
public class Sincronizacion : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected Sincronizacion()
    {
    }

    /// <summary>Inicia una sincronización en estado <see cref="ResultadoSincronizacion.EnCurso"/>.</summary>
    public Sincronizacion(string proveedor, string tipo, DateTime inicioUtc)
    {
        Proveedor = Guard.Texto(proveedor, 30, nameof(proveedor));
        Tipo = Guard.Texto(tipo, 30, nameof(tipo));
        InicioUtc = inicioUtc;
        Resultado = ResultadoSincronizacion.EnCurso;
    }

    /// <summary>Proveedor (hoy, un simulador).</summary>
    public string Proveedor { get; private set; } = null!;

    /// <summary>Tipo de sincronización (p. ej. cursos, matrículas, eventos).</summary>
    public string Tipo { get; private set; } = null!;

    /// <summary>Inicio en UTC.</summary>
    public DateTime InicioUtc { get; private set; }

    /// <summary>Fin en UTC; <c>null</c> mientras está en curso.</summary>
    public DateTime? FinUtc { get; private set; }

    /// <summary>Resultado.</summary>
    public ResultadoSincronizacion Resultado { get; private set; } = ResultadoSincronizacion.EnCurso;

    /// <summary>Detalle libre (resumen o error).</summary>
    public string? Detalle { get; private set; }

    /// <summary>
    /// Registra o reemplaza el detalle mientras la sincronización sigue en curso (p. ej. el periodo solicitado, para
    /// que la bitácora lo muestre antes de cerrarse).
    /// </summary>
    /// <exception cref="InvalidOperationException">Si la sincronización ya fue cerrada.</exception>
    public void RegistrarDetalle(string? detalle)
    {
        if (Resultado != ResultadoSincronizacion.EnCurso)
        {
            throw new InvalidOperationException("La sincronización ya fue cerrada.");
        }

        Detalle = string.IsNullOrWhiteSpace(detalle) ? null : detalle.Trim();
    }

    /// <summary>Cierra la sincronización como exitosa.</summary>
    public void CompletarExitosa(DateTime finUtc, string? detalle = null)
        => Completar(ResultadoSincronizacion.Exitosa, finUtc, detalle);

    /// <summary>Cierra la sincronización como fallida.</summary>
    public void CompletarFallida(DateTime finUtc, string detalle)
        => Completar(ResultadoSincronizacion.Fallida, finUtc, Guard.Texto(detalle, int.MaxValue, nameof(detalle)));

    private void Completar(ResultadoSincronizacion resultado, DateTime finUtc, string? detalle)
    {
        if (Resultado != ResultadoSincronizacion.EnCurso)
        {
            throw new InvalidOperationException("La sincronización ya fue cerrada.");
        }

        if (finUtc < InicioUtc)
        {
            throw new ArgumentException("El fin no puede ser anterior al inicio.", nameof(finUtc));
        }

        FinUtc = finUtc;
        Resultado = resultado;
        Detalle = string.IsNullOrWhiteSpace(detalle) ? null : detalle.Trim();
    }
}
