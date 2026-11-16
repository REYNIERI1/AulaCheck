import '../../sesiones/domain/modelos_sesiones.dart';

class SesionReporte {
  const SesionReporte({
    required this.sesionId,
    required this.titulo,
    required this.inicioRealUtc,
    required this.porcentajeAsistencia,
  });

  final int sesionId;
  final String titulo;
  final DateTime inicioRealUtc;
  final double porcentajeAsistencia;

  factory SesionReporte.fromJson(Map<String, dynamic> j) => SesionReporte(
    sesionId: entero(j['sesionId']),
    titulo: texto(j['titulo']),
    inicioRealUtc: utc(j['inicioRealUtc']),
    porcentajeAsistencia: decimal(j['porcentajeAsistencia']),
  );
}

class EstudianteReporte {
  const EstudianteReporte({
    required this.estudianteId,
    required this.numeroCuenta,
    required this.nombreCompleto,
    required this.porcentajeAsistencia,
    required this.enRiesgo,
  });

  final int estudianteId;
  final String numeroCuenta;
  final String nombreCompleto;
  final double porcentajeAsistencia;
  final bool enRiesgo;

  factory EstudianteReporte.fromJson(Map<String, dynamic> j) =>
      EstudianteReporte(
        estudianteId: entero(j['estudianteId']),
        numeroCuenta: texto(j['numeroCuenta']),
        nombreCompleto: texto(j['nombreCompleto']),
        porcentajeAsistencia: decimal(j['porcentajeAsistencia']),
        enRiesgo: j['enRiesgo'] == true,
      );
}

/// `ReporteAsignaturaDto` (solo lo que usa el dashboard).
class ReporteAsignatura {
  const ReporteAsignatura({
    required this.umbralRiesgo,
    required this.sesiones,
    required this.estudiantes,
    required this.totalSesiones,
    required this.presentes,
    required this.tardes,
    required this.ausentes,
    required this.justificados,
    required this.porcentajeAsistencia,
    required this.estudiantesEnRiesgo,
  });

  final double umbralRiesgo;
  final List<SesionReporte> sesiones;
  final List<EstudianteReporte> estudiantes;
  final int totalSesiones;
  final int presentes;
  final int tardes;
  final int ausentes;
  final int justificados;
  final double porcentajeAsistencia;
  final int estudiantesEnRiesgo;

  bool get sinDatos => totalSesiones == 0 && sesiones.isEmpty;
  int get registros => presentes + tardes + ausentes + justificados;
  List<EstudianteReporte> get enRiesgo =>
      estudiantes.where((e) => e.enRiesgo).toList();

  factory ReporteAsignatura.fromJson(Map<String, dynamic> j) {
    final t = j['totales'] is Map ? j['totales'] as Map : const {};
    return ReporteAsignatura(
      umbralRiesgo: decimal(j['umbralRiesgo']),
      sesiones: listaJson(j['sesiones']).map(SesionReporte.fromJson).toList(),
      estudiantes: listaJson(j['estudiantes'])
          .map(EstudianteReporte.fromJson)
          .toList(),
      totalSesiones: entero(t['sesiones']),
      presentes: entero(t['presentes']),
      tardes: entero(t['tardes']),
      ausentes: entero(t['ausentes']),
      justificados: entero(t['justificados']),
      porcentajeAsistencia: decimal(t['porcentajeAsistencia']),
      estudiantesEnRiesgo: entero(t['estudiantesEnRiesgo']),
    );
  }
}
