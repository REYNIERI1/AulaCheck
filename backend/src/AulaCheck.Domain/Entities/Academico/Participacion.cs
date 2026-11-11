using AulaCheck.Domain.Common;

namespace AulaCheck.Domain.Entities.Academico;

/// <summary>
/// Un intervalo de conexión de un estudiante a una sesión (tabla <c>academico.Participaciones</c>).
/// Si el estudiante se reconecta, se registra una participación nueva por cada intervalo.
/// </summary>
public class Participacion : Entity<long>
{
    /// <summary>Constructor para EF Core.</summary>
    protected Participacion()
    {
    }

    /// <summary>Registra una entrada; la salida queda abierta hasta <see cref="RegistrarSalida"/>.</summary>
    /// <exception cref="ArgumentException">Si la salida indicada es anterior a la entrada.</exception>
    public Participacion(int sesionClaseId, int estudianteId, DateTime entradaUtc, DateTime? salidaUtc = null)
    {
        SesionClaseId = sesionClaseId;
        EstudianteId = estudianteId;
        EntradaUtc = entradaUtc;
        if (salidaUtc is not null)
        {
            RegistrarSalida(salidaUtc.Value);
        }
    }

    /// <summary>Sesión de clase.</summary>
    public int SesionClaseId { get; private set; }

    /// <summary>Estudiante.</summary>
    public int EstudianteId { get; private set; }

    /// <summary>Momento de entrada en UTC.</summary>
    public DateTime EntradaUtc { get; private set; }

    /// <summary>Momento de salida en UTC; <c>null</c> si sigue conectado.</summary>
    public DateTime? SalidaUtc { get; private set; }

    /// <summary>Indica si el intervalo sigue abierto.</summary>
    public bool SigueConectado => SalidaUtc is null;

    /// <summary>Sesión de clase.</summary>
    public SesionClase SesionClase { get; private set; } = null!;

    /// <summary>Estudiante.</summary>
    public Estudiante Estudiante { get; private set; } = null!;

    /// <summary>Cierra el intervalo de conexión.</summary>
    /// <exception cref="ArgumentException">Si la salida es anterior a la entrada.</exception>
    public void RegistrarSalida(DateTime salidaUtc)
    {
        if (salidaUtc < EntradaUtc)
        {
            throw new ArgumentException("La salida no puede ser anterior a la entrada.", nameof(salidaUtc));
        }

        SalidaUtc = salidaUtc;
    }
}
