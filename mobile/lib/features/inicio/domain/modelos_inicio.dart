int _int(Object? v) => v is num ? v.toInt() : 0;
double _dec(Object? v) => v is num ? v.toDouble() : 0;
DateTime? _utcOrNull(Object? v) =>
    v is String ? DateTime.parse(v).toUtc() : null;

/// `GET /api/docentes/me/asignaturas`.
class AsignaturaDocente {
  const AsignaturaDocente({
    required this.id,
    required this.codigo,
    required this.nombre,
    required this.seccion,
    required this.periodo,
    required this.estudiantesMatriculados,
  });

  final int id;
  final String codigo;
  final String nombre;
  final String seccion;
  final String periodo;
  final int estudiantesMatriculados;

  factory AsignaturaDocente.fromJson(Map<String, dynamic> j) =>
      AsignaturaDocente(
        id: _int(j['id']),
        codigo: j['codigo'] as String,
        nombre: j['nombre'] as String,
        seccion: j['seccion'] as String,
        periodo: j['periodo'] as String,
        estudiantesMatriculados: _int(j['estudiantesMatriculados']),
      );
}

/// `GET /api/estudiantes/me/matriculas`.
class MatriculaEstudiante {
  const MatriculaEstudiante({
    required this.asignaturaId,
    required this.codigo,
    required this.nombre,
    required this.seccion,
    required this.periodo,
    required this.estado,
  });

  final int asignaturaId;
  final String codigo;
  final String nombre;
  final String seccion;
  final String periodo;

  /// `Activa` | `Retirada`.
  final String estado;

  bool get activa => estado == 'Activa';

  factory MatriculaEstudiante.fromJson(Map<String, dynamic> j) =>
      MatriculaEstudiante(
        asignaturaId: _int(j['asignaturaId']),
        codigo: j['codigo'] as String,
        nombre: j['nombre'] as String,
        seccion: j['seccion'] as String,
        periodo: j['periodo'] as String,
        estado: j['estado'] as String,
      );
}

/// `GET /api/estudiantes/me/resumen-asistencia` (ResumenAsignaturaEstudianteDto).
class ResumenAsistenciaAsignatura {
  const ResumenAsistenciaAsignatura({
    required this.asignaturaId,
    required this.codigo,
    required this.nombre,
    required this.sesiones,
    required this.presentes,
    required this.tardes,
    required this.ausentes,
    required this.justificados,
    required this.porcentajeAsistencia,
    required this.porcentajeAsistenciaConJustificados,
    required this.enRiesgo,
  });

  final int asignaturaId;
  final String codigo;
  final String nombre;
  final int sesiones;
  final int presentes;
  final int tardes;
  final int ausentes;
  final int justificados;
  final double porcentajeAsistencia;
  final double porcentajeAsistenciaConJustificados;
  final bool enRiesgo;

  factory ResumenAsistenciaAsignatura.fromJson(Map<String, dynamic> j) {
    final a = (j['asignatura'] as Map<String, dynamic>?) ?? const {};
    return ResumenAsistenciaAsignatura(
      asignaturaId: _int(a['id']),
      codigo: (a['codigo'] as String?) ?? '',
      nombre: (a['nombre'] as String?) ?? '',
      sesiones: _int(j['sesiones']),
      presentes: _int(j['presentes']),
      tardes: _int(j['tardes']),
      ausentes: _int(j['ausentes']),
      justificados: _int(j['justificados']),
      porcentajeAsistencia: _dec(j['porcentajeAsistencia']),
      porcentajeAsistenciaConJustificados: _dec(
        j['porcentajeAsistenciaConJustificados'],
      ),
      enRiesgo: j['enRiesgo'] == true,
    );
  }
}

/// Conteos reales para el inicio del Administrador.
class ConteosAdmin {
  const ConteosAdmin({
    required this.asignaturas,
    required this.estudiantes,
    required this.usuarios,
  });
  final int asignaturas;
  final int estudiantes;
  final int usuarios;
}

/// `SincronizacionDto` (solo los campos que muestra la app).
class SincronizacionCanvas {
  const SincronizacionCanvas({
    required this.id,
    required this.proveedor,
    required this.periodo,
    required this.inicioUtc,
    required this.finUtc,
    required this.resultado,
    required this.resumen,
    required this.errores,
    required this.advertencias,
  });

  final int id;
  final String proveedor;
  final String periodo;
  final DateTime? inicioUtc;
  final DateTime? finUtc;

  /// `EnCurso` | `Exitosa` | `Fallida`.
  final String resultado;

  /// Entidad -> (concepto -> cantidad). P. ej. `cursos -> {creados: 2}`.
  final Map<String, Map<String, int>> resumen;
  final int errores;
  final int advertencias;

  factory SincronizacionCanvas.fromJson(Map<String, dynamic> j) {
    final resumen = <String, Map<String, int>>{};
    final r = j['resumen'];
    if (r is Map) {
      r.forEach((k, v) {
        if (v is Map) {
          resumen[k.toString()] = {
            for (final e in v.entries)
              if (e.value is num) e.key.toString(): (e.value as num).toInt(),
          };
        }
      });
    }
    return SincronizacionCanvas(
      id: _int(j['id']),
      proveedor: (j['proveedor'] as String?) ?? '',
      periodo: (j['periodo'] as String?) ?? '',
      inicioUtc: _utcOrNull(j['inicioUtc']),
      finUtc: _utcOrNull(j['finUtc']),
      resultado: (j['resultado'] as String?) ?? '',
      resumen: resumen,
      errores: j['errores'] is List ? (j['errores'] as List).length : 0,
      advertencias: j['advertencias'] is List
          ? (j['advertencias'] as List).length
          : 0,
    );
  }
}
