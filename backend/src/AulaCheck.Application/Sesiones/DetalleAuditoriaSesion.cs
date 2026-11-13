using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using AulaCheck.Domain.Entities.Academico;

namespace AulaCheck.Application.Sesiones;

/// <summary>
/// JSON del campo <c>Detalle</c> de la auditoría de sesiones. Solo contiene datos de la sesión (título, horarios,
/// parámetros, serie, horas reales y motivo): nunca tokens, contraseñas, hashes, correos, números de cuenta ni
/// cabeceras. Todas las fechas se escriben en UTC (ISO 8601 con <c>Z</c>).
/// </summary>
public static class DetalleAuditoriaSesion
{
    /// <summary>
    /// Escapa solo los caracteres sensibles para HTML y los de control; deja legibles las letras con tilde. Así el
    /// detalle más largo posible (motivo de 500 caracteres) queda muy por debajo de 4000.
    /// </summary>
    private static readonly JsonWriterOptions Opciones = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary><c>Creada</c>: valores iniciales y, si aplica, la serie.</summary>
    public static string Creada(SesionClase sesion, Guid? serieId)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return Escribir(w =>
        {
            w.WriteString("titulo", sesion.Titulo);
            w.WriteString("inicioProgramadoUtc", ComoUtc(sesion.InicioProgramadoUtc));
            w.WriteString("finProgramadoUtc", ComoUtc(sesion.FinProgramadoUtc));
            w.WriteNumber("toleranciaMinutos", sesion.ToleranciaMinutos);
            w.WriteNumber("porcentajeMinimo", sesion.PorcentajeMinimo);
            w.WriteBoolean("parametrosPersonalizados", sesion.ParametrosPersonalizados);
            if (serieId is { } serie)
            {
                w.WriteString("serieId", serie);
            }
        });
    }

    /// <summary><c>Modificada</c>: solo los campos cambiados, <c>{campo:{antes,despues}}</c>.</summary>
    public static string Modificada(IEnumerable<CambioSesion> cambios)
    {
        ArgumentNullException.ThrowIfNull(cambios);
        return Escribir(w =>
        {
            foreach (var cambio in cambios)
            {
                w.WriteStartObject(cambio.Campo);
                w.WritePropertyName("antes");
                Valor(w, cambio.Antes);
                w.WritePropertyName("despues");
                Valor(w, cambio.Despues);
                w.WriteEndObject();
            }
        });
    }

    /// <summary><c>Iniciada</c>: la hora real de inicio.</summary>
    public static string Iniciada(DateTime inicioRealUtc)
        => Escribir(w => w.WriteString("inicioRealUtc", ComoUtc(inicioRealUtc)));

    /// <summary><c>Finalizada</c>: la hora real de fin.</summary>
    public static string Finalizada(DateTime finRealUtc)
        => Escribir(w => w.WriteString("finRealUtc", ComoUtc(finRealUtc)));

    /// <summary><c>Cancelada</c>: el motivo (o <c>null</c>).</summary>
    public static string Cancelada(string? motivo)
        => Escribir(w =>
        {
            if (motivo is null)
            {
                w.WriteNull("motivo");
            }
            else
            {
                w.WriteString("motivo", motivo);
            }
        });

    /// <summary>
    /// <c>ParticipanteVinculado</c> (Fase 7): <c>{reunionId, idParticipanteExterno, estudianteId, eventos}</c>, sin
    /// correo ni nombre.
    /// </summary>
    public static string ParticipanteVinculado(int reunionId, string idParticipanteExterno, int estudianteId, int eventos)
    {
        ArgumentNullException.ThrowIfNull(idParticipanteExterno);
        return Escribir(w =>
        {
            w.WriteNumber("reunionId", reunionId);
            w.WriteString("idParticipanteExterno", idParticipanteExterno);
            w.WriteNumber("estudianteId", estudianteId);
            w.WriteNumber("eventos", eventos);
        });
    }

    /// <summary>Máximo de cambios de estado que se escriben en el detalle (el resto se cuenta en <c>cambiosOmitidos</c>).</summary>
    public const int MaxCambiosEnDetalle = 40;

    /// <summary>
    /// <c>AsistenciaProcesada</c> (Fase 8): <c>{totales, duracionRealMinutos, sesionCorta, confirmarSesionCorta}</c>,
    /// sin datos personales.
    /// </summary>
    public static string AsistenciaProcesada(Asistencia.TotalesAsistencia totales, decimal duracionRealMinutos, bool sesionCorta, bool confirmarSesionCorta)
    {
        ArgumentNullException.ThrowIfNull(totales);
        return Escribir(w =>
        {
            Totales(w, totales);
            w.WriteNumber("duracionRealMinutos", duracionRealMinutos);
            w.WriteBoolean("sesionCorta", sesionCorta);
            w.WriteBoolean("confirmarSesionCorta", confirmarSesionCorta);
        });
    }

    /// <summary>
    /// <c>AsistenciaRecalculada</c> (Fase 8): totales, conteos y cambios de estado (solo Id), sin datos personales.
    /// Se escriben como máximo <see cref="MaxCambiosEnDetalle"/> cambios para no superar 4000 caracteres.
    /// </summary>
    public static string AsistenciaRecalculada(Asistencia.ResultadoRecalculo resultado)
    {
        ArgumentNullException.ThrowIfNull(resultado);
        return Escribir(w =>
        {
            Totales(w, resultado.Totales);
            w.WriteNumber("nuevas", resultado.Nuevas);
            w.WriteNumber("actualizadas", resultado.Actualizadas);
            w.WriteNumber("sinCambios", resultado.SinCambios);
            w.WriteNumber("manualesConservadas", resultado.ManualesConservadas);
            w.WriteStartArray("cambiosDeEstado");
            foreach (var cambio in resultado.CambiosDeEstado.Take(MaxCambiosEnDetalle))
            {
                w.WriteStartObject();
                w.WriteNumber("estudianteId", cambio.EstudianteId);
                w.WriteString("anterior", cambio.Anterior.ToString());
                w.WriteString("nuevo", cambio.Nuevo.ToString());
                w.WriteEndObject();
            }

            w.WriteEndArray();
            if (resultado.CambiosDeEstado.Count > MaxCambiosEnDetalle)
            {
                w.WriteNumber("cambiosOmitidos", resultado.CambiosDeEstado.Count - MaxCambiosEnDetalle);
            }
        });
    }

    private static void Totales(Utf8JsonWriter w, Asistencia.TotalesAsistencia t)
    {
        w.WriteStartObject("totales");
        w.WriteNumber("total", t.Total);
        w.WriteNumber("presentes", t.Presentes);
        w.WriteNumber("tardes", t.Tardes);
        w.WriteNumber("ausentes", t.Ausentes);
        w.WriteNumber("justificados", t.Justificados);
        w.WriteEndObject();
    }

    private static string Escribir(Action<Utf8JsonWriter> contenido)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Opciones))
        {
            writer.WriteStartObject();
            contenido(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void Valor(Utf8JsonWriter w, object? valor)
    {
        switch (valor)
        {
            case null:
                w.WriteNullValue();
                break;
            case string s:
                w.WriteStringValue(s);
                break;
            case DateTime d:
                w.WriteStringValue(ComoUtc(d));
                break;
            case int i:
                w.WriteNumberValue(i);
                break;
            case decimal m:
                w.WriteNumberValue(m);
                break;
            case bool b:
                w.WriteBooleanValue(b);
                break;
            case Guid g:
                w.WriteStringValue(g);
                break;
            default:
                // Los cambios del dominio solo usan los tipos anteriores; cualquier otro se escribe como texto invariable.
                w.WriteStringValue(Convert.ToString(valor, CultureInfo.InvariantCulture));
                break;
        }
    }

    /// <summary>Las fechas leídas de SQL Server llegan con <c>Kind = Unspecified</c>, pero siempre son UTC.</summary>
    private static DateTime ComoUtc(DateTime fecha)
        => fecha.Kind == DateTimeKind.Utc ? fecha : DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
}
