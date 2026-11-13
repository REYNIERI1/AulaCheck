namespace AulaCheck.Application.Zoom;

/// <summary>Participación guardada (fila de <c>academico.Participaciones</c> de la sesión).</summary>
/// <param name="Id">Id de la fila.</param>
/// <param name="EstudianteId">Estudiante.</param>
/// <param name="EntradaUtc">Entrada.</param>
/// <param name="SalidaUtc">Salida, o <c>null</c>.</param>
public sealed record ParticipacionExistente(long Id, int EstudianteId, DateTime EntradaUtc, DateTime? SalidaUtc);

/// <summary>Participación que hay que insertar.</summary>
/// <param name="EstudianteId">Estudiante.</param>
/// <param name="EntradaUtc">Entrada.</param>
/// <param name="SalidaUtc">Salida, o <c>null</c>.</param>
public sealed record ParticipacionNueva(int EstudianteId, DateTime EntradaUtc, DateTime? SalidaUtc);

/// <summary>Participación existente cuya salida cambia (la entrada es la misma).</summary>
/// <param name="Id">Id de la fila.</param>
/// <param name="EstudianteId">Estudiante.</param>
/// <param name="EntradaUtc">Entrada (no cambia).</param>
/// <param name="SalidaAnteriorUtc">Salida guardada.</param>
/// <param name="SalidaNuevaUtc">Salida que debe quedar (puede ser <c>null</c>).</param>
public sealed record ParticipacionActualizada(long Id, int EstudianteId, DateTime EntradaUtc, DateTime? SalidaAnteriorUtc, DateTime? SalidaNuevaUtc);

/// <summary>Cambios que deja el estado deseado frente al guardado.</summary>
/// <param name="Insertar">Filas faltantes.</param>
/// <param name="Actualizar">Filas cuya salida cambia (conservan su Id).</param>
/// <param name="Eliminar">Ids de las filas sobrantes.</param>
/// <param name="SinCambios">Ids de las filas idénticas (no se tocan).</param>
public sealed record PlanConciliacion(
    IReadOnlyList<ParticipacionNueva> Insertar,
    IReadOnlyList<ParticipacionActualizada> Actualizar,
    IReadOnlyList<long> Eliminar,
    IReadOnlyList<long> SinCambios)
{
    /// <summary>Indica si no hay nada que escribir.</summary>
    public bool SinEscrituras => Insertar.Count == 0 && Actualizar.Count == 0 && Eliminar.Count == 0;
}

/// <summary>
/// Conciliación pura (regla 8): compara los intervalos deseados de los estudiantes afectados con sus participaciones
/// guardadas. La identidad de una fila es (<c>EstudianteId</c>, <c>EntradaUtc</c>), igual que el índice único
/// (<c>SesionClaseId</c>, <c>EstudianteId</c>, <c>EntradaUtc</c>): misma entrada y misma salida → sin cambios;
/// misma entrada y otra salida → actualizar; entrada deseada sin fila → insertar; fila sin entrada deseada →
/// eliminar. Las filas de estudiantes no afectados se ignoran (no aparecen en ninguna lista).
/// </summary>
public static class ConciliadorParticipaciones
{
    /// <summary>Calcula el plan de conciliación.</summary>
    /// <param name="existentes">Participaciones guardadas de la sesión (pueden incluir otros estudiantes).</param>
    /// <param name="deseadas">Intervalos definitivos por estudiante (p. ej.
    /// <see cref="ResultadoIntervalos.IntervalosPorEstudiante"/>). Cada estudiante presente es un estudiante afectado.</param>
    /// <param name="estudiantesAfectadosAdicionales">Estudiantes afectados que no figuran en <paramref name="deseadas"/>:
    /// se les desea una lista vacía (se eliminan todas sus filas).</param>
    /// <exception cref="ArgumentException">Si un estudiante deseado tiene dos intervalos con la misma entrada.</exception>
    public static PlanConciliacion Conciliar(
        IEnumerable<ParticipacionExistente> existentes,
        IReadOnlyDictionary<int, IReadOnlyList<IntervaloConexion>> deseadas,
        IEnumerable<int>? estudiantesAfectadosAdicionales = null)
    {
        ArgumentNullException.ThrowIfNull(existentes);
        ArgumentNullException.ThrowIfNull(deseadas);

        var afectados = new SortedSet<int>(deseadas.Keys);
        if (estudiantesAfectadosAdicionales is not null)
        {
            afectados.UnionWith(estudiantesAfectadosAdicionales);
        }

        // Filas guardadas de los afectados, por (estudiante, entrada). Si (por error) hubiera dos con la misma clave,
        // se conserva la de menor Id y las demás se eliminan.
        var guardadas = new Dictionary<(int EstudianteId, long Ticks), ParticipacionExistente>();
        var eliminar = new List<long>();
        foreach (var fila in existentes.Where(fila => afectados.Contains(fila.EstudianteId)).OrderBy(fila => fila.Id))
        {
            if (!guardadas.TryAdd((fila.EstudianteId, fila.EntradaUtc.Ticks), fila))
            {
                eliminar.Add(fila.Id);
            }
        }

        var insertar = new List<ParticipacionNueva>();
        var actualizar = new List<ParticipacionActualizada>();
        var sinCambios = new List<long>();
        var usadas = new HashSet<long>();

        foreach (var estudianteId in afectados)
        {
            if (!deseadas.TryGetValue(estudianteId, out var intervalos) || intervalos is null)
            {
                continue;
            }

            var entradasVistas = new HashSet<long>();
            foreach (var intervalo in intervalos.OrderBy(intervalo => intervalo.EntradaUtc))
            {
                ArgumentNullException.ThrowIfNull(intervalo);
                if (!entradasVistas.Add(intervalo.EntradaUtc.Ticks))
                {
                    throw new ArgumentException("Un estudiante tiene dos intervalos deseados con la misma entrada.", nameof(deseadas));
                }

                if (guardadas.TryGetValue((estudianteId, intervalo.EntradaUtc.Ticks), out var fila))
                {
                    usadas.Add(fila.Id);
                    if (MismaSalida(fila.SalidaUtc, intervalo.SalidaUtc))
                    {
                        sinCambios.Add(fila.Id);
                    }
                    else
                    {
                        actualizar.Add(new ParticipacionActualizada(fila.Id, estudianteId, fila.EntradaUtc, fila.SalidaUtc, intervalo.SalidaUtc));
                    }
                }
                else
                {
                    insertar.Add(new ParticipacionNueva(estudianteId, intervalo.EntradaUtc, intervalo.SalidaUtc));
                }
            }
        }

        eliminar.AddRange(guardadas.Values.Where(fila => !usadas.Contains(fila.Id)).Select(fila => fila.Id));
        eliminar.Sort();

        return new PlanConciliacion(insertar, actualizar, eliminar, sinCambios);
    }

    private static bool MismaSalida(DateTime? a, DateTime? b)
        => a is null ? b is null : b is not null && a.Value.Ticks == b.Value.Ticks;
}
