using AulaCheck.Domain.Common;
using AulaCheck.Domain.Enums;

namespace AulaCheck.Domain.Entities.Integracion;

/// <summary>
/// Relaciona una entidad académica con su identificador en un proveedor externo
/// (tabla <c>integracion.VinculosExternos</c>). Es polimórfica (<see cref="TipoEntidad"/> + <see cref="EntidadId"/>),
/// por eso no tiene FK física.
/// Hoy los proveedores son simuladores (p. ej. <c>CanvasSimulator</c>); no existe integración real con Canvas.
/// </summary>
public class VinculoExterno : Entity
{
    /// <summary>Constructor para EF Core.</summary>
    protected VinculoExterno()
    {
    }

    /// <summary>Crea un vínculo entre una entidad académica y su identificador externo.</summary>
    public VinculoExterno(string proveedor, TipoEntidadExterna tipoEntidad, int entidadId, string idExterno)
    {
        Proveedor = Guard.Texto(proveedor, 30, nameof(proveedor));
        TipoEntidad = Guard.Enum(tipoEntidad, nameof(tipoEntidad));
        EntidadId = Guard.IdPositivo(entidadId, nameof(entidadId));
        IdExterno = Guard.Texto(idExterno, 100, nameof(idExterno));
    }

    /// <summary>Proveedor de origen (hoy, un simulador como <c>CanvasSimulator</c>).</summary>
    public string Proveedor { get; private set; } = null!;

    /// <summary>Tipo de la entidad académica vinculada.</summary>
    public TipoEntidadExterna TipoEntidad { get; private set; }

    /// <summary>Id de la entidad académica vinculada.</summary>
    public int EntidadId { get; private set; }

    /// <summary>Identificador de la entidad en el proveedor.</summary>
    public string IdExterno { get; private set; } = null!;
}
