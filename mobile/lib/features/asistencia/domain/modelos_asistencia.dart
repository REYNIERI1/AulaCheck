import '../../../core/theme/colores_asistencia.dart';
import '../../sesiones/domain/modelos_sesiones.dart';

/// `AsistenciaDto`.
class FilaAsistencia {
  const FilaAsistencia({
    required this.estudianteId,
    required this.numeroCuenta,
    required this.nombreCompleto,
    required this.estadoApi,
    required this.minutosConectado,
    required this.porcentajeConexion,
    required this.numeroReconexiones,
    required this.esAjusteManual,
    required this.explicacion,
  });

  final int estudianteId;
  final String numeroCuenta;
  final String nombreCompleto;
  final String estadoApi;
  final double minutosConectado;
  final double porcentajeConexion;
  final int numeroReconexiones;
  final bool esAjusteManual;

  /// Texto de la explicación del cálculo (viene del servidor).
  final String explicacion;

  EstadoAsistencia? get estado => EstadoAsistencia.fromApi(estadoApi);

  factory FilaAsistencia.fromJson(Map<String, dynamic> j) => FilaAsistencia(
    estudianteId: entero(j['estudianteId']),
    numeroCuenta: texto(j['numeroCuenta']),
    nombreCompleto: texto(j['nombreCompleto']),
    estadoApi: texto(j['estado']),
    minutosConectado: decimal(j['minutosConectado']),
    porcentajeConexion: decimal(j['porcentajeConexion']),
    numeroReconexiones: entero(j['numeroReconexiones']),
    esAjusteManual: j['esAjusteManual'] == true,
    explicacion: j['explicacion'] is Map
        ? texto((j['explicacion'] as Map)['texto'])
        : '',
  );
}

/// `ResumenAsistenciaDto`.
class ResumenAsistencia {
  const ResumenAsistencia({
    required this.duracionRealMinutos,
    required this.toleranciaMinutos,
    required this.porcentajeMinimo,
    required this.total,
    required this.presentes,
    required this.tardes,
    required this.ausentes,
    required this.justificados,
    required this.porcentajeAsistencia,
    required this.porcentajeAsistenciaConJustificados,
  });

  final double duracionRealMinutos;
  final int toleranciaMinutos;
  final double porcentajeMinimo;
  final int total;
  final int presentes;
  final int tardes;
  final int ausentes;
  final int justificados;
  final double porcentajeAsistencia;
  final double porcentajeAsistenciaConJustificados;

  factory ResumenAsistencia.fromJson(Map<String, dynamic> j) =>
      ResumenAsistencia(
        duracionRealMinutos: decimal(j['duracionRealMinutos']),
        toleranciaMinutos: entero(j['toleranciaMinutos']),
        porcentajeMinimo: decimal(j['porcentajeMinimo']),
        total: entero(j['total']),
        presentes: entero(j['presentes']),
        tardes: entero(j['tardes']),
        ausentes: entero(j['ausentes']),
        justificados: entero(j['justificados']),
        porcentajeAsistencia: decimal(j['porcentajeAsistencia']),
        porcentajeAsistenciaConJustificados: decimal(
          j['porcentajeAsistenciaConJustificados'],
        ),
      );
}

/// Resumen + filas (+ advertencias en la vista previa).
class AsistenciaSesion {
  const AsistenciaSesion({
    required this.resumen,
    required this.filas,
    this.advertencias = const [],
  });

  final ResumenAsistencia resumen;
  final List<FilaAsistencia> filas;
  final List<String> advertencias;

  bool get margenPendiente => advertencias.contains('MARGEN_EVENTOS_PENDIENTE');

  factory AsistenciaSesion.fromJson(Map<String, dynamic> j) => AsistenciaSesion(
    resumen: ResumenAsistencia.fromJson(
      j['resumen'] is Map<String, dynamic>
          ? j['resumen'] as Map<String, dynamic>
          : const {},
    ),
    filas: listaJson(j['filas']).map(FilaAsistencia.fromJson).toList(),
    advertencias: j['advertencias'] is List
        ? (j['advertencias'] as List).whereType<String>().toList()
        : const [],
  );
}

class CambioEstado {
  const CambioEstado({
    required this.estudianteId,
    required this.anterior,
    required this.nuevo,
  });
  final int estudianteId;
  final String anterior;
  final String nuevo;

  factory CambioEstado.fromJson(Map<String, dynamic> j) => CambioEstado(
    estudianteId: entero(j['estudianteId']),
    anterior: texto(j['anterior']),
    nuevo: texto(j['nuevo']),
  );
}

/// Resultado de `recalcular`.
class ResultadoRecalculo {
  const ResultadoRecalculo({
    required this.nuevas,
    required this.actualizadas,
    required this.sinCambios,
    required this.manualesConservadas,
    required this.cambiosDeEstado,
  });

  final int nuevas;
  final int actualizadas;
  final int sinCambios;
  final int manualesConservadas;
  final List<CambioEstado> cambiosDeEstado;

  factory ResultadoRecalculo.fromJson(Map<String, dynamic> j) =>
      ResultadoRecalculo(
        nuevas: entero(j['nuevas']),
        actualizadas: entero(j['actualizadas']),
        sinCambios: entero(j['sinCambios']),
        manualesConservadas: entero(j['manualesConservadas']),
        cambiosDeEstado: listaJson(j['cambiosDeEstado'])
            .map(CambioEstado.fromJson)
            .toList(),
      );
}

/// `AjusteAsistenciaDto`.
class AjusteAsistencia {
  const AjusteAsistencia({
    required this.id,
    required this.estadoAnterior,
    required this.estadoNuevo,
    required this.motivo,
    required this.usuarioNombre,
    required this.fechaUtc,
  });

  final int id;
  final String estadoAnterior;
  final String estadoNuevo;
  final String motivo;
  final String usuarioNombre;
  final DateTime fechaUtc;

  factory AjusteAsistencia.fromJson(Map<String, dynamic> j) => AjusteAsistencia(
    id: entero(j['id']),
    estadoAnterior: texto(j['estadoAnterior']),
    estadoNuevo: texto(j['estadoNuevo']),
    motivo: texto(j['motivo']),
    usuarioNombre: j['usuario'] is Map
        ? texto((j['usuario'] as Map)['nombreCompleto'])
        : '',
    fechaUtc: utc(j['fechaUtc']),
  );
}
