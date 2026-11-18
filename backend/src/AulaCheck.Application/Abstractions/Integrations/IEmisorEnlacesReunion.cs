namespace AulaCheck.Application.Abstractions.Integrations;

/// <summary>
/// Puerto para obtener el enlace de ingreso a una reunión REAL (hoy, Jitsi as a Service). El enlace lleva un JWT
/// firmado en el servidor con la identidad del participante; ninguna clave sale del backend.
/// </summary>
public interface IEmisorEnlacesReunion
{
    /// <summary>Nombre del proveedor (<c>JitsiJaaS</c>).</summary>
    string Proveedor { get; }

    /// <summary>Indica si la integración está habilitada y configurada.</summary>
    bool Habilitado { get; }

    /// <summary>Crea el enlace de ingreso a la sala (vigencia corta) para el participante.</summary>
    string CrearEnlace(string sala, IdentidadReunion identidad, bool moderador);
}

/// <summary>Identidad con la que un participante entra a la reunión (datos personales: no registrar en logs).</summary>
/// <param name="Id">Identificador estable en AulaCheck (p. ej. <c>est-12</c>).</param>
/// <param name="Nombre">Nombre completo.</param>
/// <param name="Email">Correo institucional: con él la ingesta identifica al estudiante.</param>
public sealed record IdentidadReunion(string Id, string Nombre, string Email)
{
    /// <summary>Representación segura para logs: solo el identificador.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id);
        return true;
    }
}
