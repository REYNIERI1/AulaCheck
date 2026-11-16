import '../../../core/theme/colores_asistencia.dart';
import '../../sesiones/domain/modelos_sesiones.dart';

/// Registro de asistencia de una sesión Procesada. Sirve para `MiAsistenciaDto`
/// (Estudiante) y para los `registros` de `HistorialEstudianteDto`.
class RegistroAsistencia {
  const RegistroAsistencia({
    required this.sesionId,
    required this.asignaturaId,
    required this.asignaturaCodigo,
    required this.titulo,
    required this.inicioRealUtc,
    required this.estadoApi,
    required this.porcentajeConexion,
    required this.minutosConectado,
    required this.esAjusteManual,
    required this.explicacion,
  });

  final int sesionId;
  final int asignaturaId;

  /// Vacío en el historial (allí solo viene `asignaturaId`).
  final String asignaturaCodigo;
  final String titulo;
  final DateTime? inicioRealUtc;
  final String estadoApi;
  final double porcentajeConexion;
  final double minutosConectado;
  final bool esAjusteManual;

  /// Texto de la explicación (del servidor). Nunca incluye el motivo del ajuste.
  final String explicacion;

  EstadoAsistencia? get estado => EstadoAsistencia.fromApi(estadoApi);

  factory RegistroAsistencia.fromJson(Map<String, dynamic> j) {
    final a = j['asignatura'] is Map ? j['asignatura'] as Map : const {};
    return RegistroAsistencia(
      sesionId: entero(j['sesionId']),
      asignaturaId: j['asignaturaId'] is num
          ? entero(j['asignaturaId'])
          : entero(a['id']),
      asignaturaCodigo: texto(a['codigo']),
      titulo: texto(j['titulo']),
      inicioRealUtc: utcONull(j['inicioRealUtc']),
      estadoApi: texto(j['estado']),
      porcentajeConexion: decimal(j['porcentajeConexion']),
      minutosConectado: decimal(j['minutosConectado']),
      esAjusteManual: j['esAjusteManual'] == true,
      explicacion: j['explicacion'] is Map
          ? texto((j['explicacion'] as Map)['texto'])
          : '',
    );
  }
}

/// Página de registros (`{items,total,pagina,tamano}`).
class PaginaRegistros {
  const PaginaRegistros({required this.items, required this.total});
  final List<RegistroAsistencia> items;
  final int total;

  factory PaginaRegistros.fromJson(Map<String, dynamic> j) => PaginaRegistros(
    items: listaJson(j['items']).map(RegistroAsistencia.fromJson).toList(),
    total: entero(j['total']),
  );
}

/// `IndicadoresEstudianteDto` (los datos de identidad son opcionales: en el
/// historial vienen aparte).
class IndicadoresEstudiante {
  const IndicadoresEstudiante({
    required this.estudianteId,
    required this.numeroCuenta,
    required this.nombreCompleto,
    required this.matriculaActiva,
    required this.sesiones,
    required this.presentes,
    required this.tardes,
    required this.ausentes,
    required this.justificados,
    required this.porcentajeAsistencia,
    required this.porcentajeAsistenciaConJustificados,
    required this.promedioConexion,
    required this.enRiesgo,
  });

  final int estudianteId;
  final String numeroCuenta;
  final String nombreCompleto;
  final bool matriculaActiva;
  final int sesiones;
  final int presentes;
  final int tardes;
  final int ausentes;
  final int justificados;
  final double porcentajeAsistencia;
  final double porcentajeAsistenciaConJustificados;
  final double promedioConexion;
  final bool enRiesgo;

  factory IndicadoresEstudiante.fromJson(Map<String, dynamic> j) =>
      IndicadoresEstudiante(
        estudianteId: entero(j['estudianteId']),
        numeroCuenta: texto(j['numeroCuenta']),
        nombreCompleto: texto(j['nombreCompleto']),
        matriculaActiva: j['matriculaActiva'] != false,
        sesiones: entero(j['sesiones']),
        presentes: entero(j['presentes']),
        tardes: entero(j['tardes']),
        ausentes: entero(j['ausentes']),
        justificados: entero(j['justificados']),
        porcentajeAsistencia: decimal(j['porcentajeAsistencia']),
        porcentajeAsistenciaConJustificados: decimal(
          j['porcentajeAsistenciaConJustificados'],
        ),
        promedioConexion: decimal(j['promedioConexion']),
        enRiesgo: j['enRiesgo'] == true,
      );
}

/// `ReporteAsignaturaDto` (tabla por estudiante y totales).
class ReporteDetallado {
  const ReporteDetallado({
    required this.umbralRiesgo,
    required this.estudiantes,
    required this.totalSesiones,
    required this.registros,
    required this.presentes,
    required this.tardes,
    required this.ausentes,
    required this.justificados,
    required this.porcentajeAsistencia,
    required this.estudiantesEnRiesgo,
  });

  final double umbralRiesgo;

  /// Orden del servidor: por número de cuenta.
  final List<IndicadoresEstudiante> estudiantes;
  final int totalSesiones;
  final int registros;
  final int presentes;
  final int tardes;
  final int ausentes;
  final int justificados;
  final double porcentajeAsistencia;
  final int estudiantesEnRiesgo;

  factory ReporteDetallado.fromJson(Map<String, dynamic> j) {
    final t = j['totales'] is Map ? j['totales'] as Map : const {};
    return ReporteDetallado(
      umbralRiesgo: decimal(j['umbralRiesgo']),
      estudiantes: listaJson(j['estudiantes'])
          .map(IndicadoresEstudiante.fromJson)
          .toList(),
      totalSesiones: entero(t['sesiones']),
      registros: entero(t['registros']),
      presentes: entero(t['presentes']),
      tardes: entero(t['tardes']),
      ausentes: entero(t['ausentes']),
      justificados: entero(t['justificados']),
      porcentajeAsistencia: decimal(t['porcentajeAsistencia']),
      estudiantesEnRiesgo: entero(t['estudiantesEnRiesgo']),
    );
  }
}

/// `HistorialEstudianteDto`.
class HistorialEstudiante {
  const HistorialEstudiante({
    required this.numeroCuenta,
    required this.nombreCompleto,
    required this.porAsignatura,
    required this.registros,
  });

  final String numeroCuenta;
  final String nombreCompleto;

  /// Id de asignatura -> indicadores.
  final Map<int, IndicadoresEstudiante> porAsignatura;
  final List<RegistroAsistencia> registros;

  factory HistorialEstudiante.fromJson(Map<String, dynamic> j) {
    final e = j['estudiante'] is Map ? j['estudiante'] as Map : const {};
    final por = <int, IndicadoresEstudiante>{};
    for (final p in listaJson(j['porAsignatura'])) {
      final a = p['asignatura'] is Map ? p['asignatura'] as Map : const {};
      if (p['indicadores'] is Map<String, dynamic>) {
        por[entero(a['id'])] = IndicadoresEstudiante.fromJson(
          p['indicadores'] as Map<String, dynamic>,
        );
      }
    }
    return HistorialEstudiante(
      numeroCuenta: texto(e['numeroCuenta']),
      nombreCompleto: texto(e['nombreCompleto']),
      porAsignatura: por,
      registros: listaJson(j['registros'])
          .map(RegistroAsistencia.fromJson)
          .toList(),
    );
  }
}

/// Rango opcional de fechas locales (ambos extremos incluidos).
class RangoFechas {
  const RangoFechas({this.desde, this.hasta});
  final DateTime? desde;
  final DateTime? hasta;

  static const vacio = RangoFechas();

  /// Parámetros `desde`/`hasta` del contrato: instantes UTC con `Z`,
  /// `desde ≤ inicio < hasta` (por eso "hasta" es el día siguiente).
  Map<String, dynamic> get query => {
    if (desde != null) 'desde': desde!.toUtc().toIso8601String(),
    if (hasta != null)
      'hasta': DateTime(
        hasta!.year,
        hasta!.month,
        hasta!.day + 1,
      ).toUtc().toIso8601String(),
  };

  @override
  bool operator ==(Object other) =>
      other is RangoFechas && other.desde == desde && other.hasta == hasta;

  @override
  int get hashCode => Object.hash(desde, hasta);
}
