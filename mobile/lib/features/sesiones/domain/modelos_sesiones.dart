import 'package:flutter/material.dart';

int entero(Object? v) => v is num ? v.toInt() : 0;
double decimal(Object? v) => v is num ? v.toDouble() : 0;
DateTime? utcONull(Object? v) =>
    v is String ? DateTime.tryParse(v)?.toUtc() : null;
DateTime utc(Object? v) =>
    utcONull(v) ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
String texto(Object? v) => v is String ? v : '';
List<Map<String, dynamic>> listaJson(Object? v) =>
    v is List ? v.whereType<Map<String, dynamic>>().toList() : const [];

/// Estados de una sesión de clase (contrato, Fase 6 y 8). Color + ícono.
enum EstadoSesionClase {
  programada('Programada', 'Programada', Icons.event),
  enCurso('EnCurso', 'En curso', Icons.play_circle),
  finalizada('Finalizada', 'Finalizada', Icons.stop_circle),
  procesada('Procesada', 'Procesada', Icons.fact_check),
  cancelada('Cancelada', 'Cancelada', Icons.cancel);

  const EstadoSesionClase(this.valorApi, this.etiqueta, this.icono);
  final String valorApi;
  final String etiqueta;
  final IconData icono;

  static EstadoSesionClase? fromApi(Object? v) {
    for (final e in values) {
      if (e.valorApi == v) return e;
    }
    return null;
  }

  /// Etiqueta legible de un valor de la API (aunque no se reconozca).
  static String etiquetaDe(String valorApi) =>
      fromApi(valorApi)?.etiqueta ?? valorApi;

  /// Colores con contraste AA sobre la superficie de cada tema.
  Color color(Brightness brillo) {
    final claro = brillo == Brightness.light;
    return switch (this) {
      programada => claro ? const Color(0xFF0D47A1) : const Color(0xFF90CAF9),
      enCurso => claro ? const Color(0xFF1B5E20) : const Color(0xFF81C784),
      finalizada => claro ? const Color(0xFF7A4F00) : const Color(0xFFFFCA28),
      procesada => claro ? const Color(0xFF4A148C) : const Color(0xFFCE93D8),
      cancelada => claro ? const Color(0xFFB71C1C) : const Color(0xFFEF9A9A),
    };
  }
}

/// Asignatura (`AsignaturaDto`, Fase 4 y 6).
class Asignatura {
  const Asignatura({
    required this.id,
    required this.codigo,
    required this.nombre,
    required this.seccion,
    required this.periodo,
    required this.activa,
    required this.docenteNombre,
    required this.estudiantesMatriculados,
  });

  final int id;
  final String codigo;
  final String nombre;
  final String seccion;
  final String periodo;
  final bool activa;
  final String? docenteNombre;
  final int estudiantesMatriculados;

  factory Asignatura.fromJson(Map<String, dynamic> j) => Asignatura(
    id: entero(j['id']),
    codigo: texto(j['codigo']),
    nombre: texto(j['nombre']),
    seccion: texto(j['seccion']),
    periodo: texto(j['periodo']),
    activa: j['activa'] != false,
    docenteNombre: j['docente'] is Map
        ? (j['docente'] as Map)['nombreCompleto'] as String?
        : null,
    estudiantesMatriculados: entero(j['estudiantesMatriculados']),
  );
}

/// `SesionDto`.
class SesionClase {
  const SesionClase({
    required this.id,
    required this.asignaturaId,
    required this.asignaturaCodigo,
    required this.asignaturaNombre,
    this.asignaturaSeccion = '',
    this.asignaturaPeriodo = '',
    required this.titulo,
    required this.inicioProgramadoUtc,
    required this.finProgramadoUtc,
    required this.inicioRealUtc,
    required this.finRealUtc,
    required this.estadoApi,
    required this.toleranciaMinutos,
    required this.porcentajeMinimo,
    required this.parametrosPersonalizados,
    required this.serieId,
  });

  final int id;
  final int asignaturaId;
  final String asignaturaCodigo;
  final String asignaturaNombre;
  final String asignaturaSeccion;
  final String asignaturaPeriodo;
  final String titulo;
  final DateTime inicioProgramadoUtc;
  final DateTime finProgramadoUtc;
  final DateTime? inicioRealUtc;
  final DateTime? finRealUtc;
  final String estadoApi;
  final int toleranciaMinutos;
  final double porcentajeMinimo;
  final bool parametrosPersonalizados;
  final String? serieId;

  EstadoSesionClase? get estado => EstadoSesionClase.fromApi(estadoApi);
  int get duracionMinutos =>
      finProgramadoUtc.difference(inicioProgramadoUtc).inMinutes;

  factory SesionClase.fromJson(Map<String, dynamic> j) {
    final a = j['asignatura'] is Map ? j['asignatura'] as Map : const {};
    return SesionClase(
      id: entero(j['id']),
      asignaturaId: entero(a['id']),
      asignaturaCodigo: texto(a['codigo']),
      asignaturaNombre: texto(a['nombre']),
      asignaturaSeccion: texto(a['seccion']),
      asignaturaPeriodo: texto(a['periodo']),
      titulo: texto(j['titulo']),
      inicioProgramadoUtc: utc(j['inicioProgramadoUtc']),
      finProgramadoUtc: utc(j['finProgramadoUtc']),
      inicioRealUtc: utcONull(j['inicioRealUtc']),
      finRealUtc: utcONull(j['finRealUtc']),
      estadoApi: texto(j['estado']),
      toleranciaMinutos: entero(j['toleranciaMinutos']),
      porcentajeMinimo: decimal(j['porcentajeMinimo']),
      parametrosPersonalizados: j['parametrosPersonalizados'] == true,
      serieId: j['serieId'] as String?,
    );
  }
}

/// Página de sesiones (`{items,total,pagina,tamano}`).
class PaginaSesiones {
  const PaginaSesiones({required this.items, required this.total});
  final List<SesionClase> items;
  final int total;

  factory PaginaSesiones.fromJson(Map<String, dynamic> j) => PaginaSesiones(
    items: listaJson(j['items']).map(SesionClase.fromJson).toList(),
    total: entero(j['total']),
  );
}

/// Datos de una sesión nueva o editada. Los instantes se envían en UTC con `Z`.
class DatosSesion {
  const DatosSesion({
    required this.titulo,
    required this.inicioUtc,
    required this.finUtc,
    this.toleranciaMinutos,
    this.porcentajeMinimo,
  });

  final String titulo;
  final DateTime inicioUtc;
  final DateTime finUtc;
  final int? toleranciaMinutos;
  final double? porcentajeMinimo;

  Map<String, dynamic> toJson() => {
    'titulo': titulo,
    'inicioProgramadoUtc': inicioUtc.toUtc().toIso8601String(),
    'finProgramadoUtc': finUtc.toUtc().toIso8601String(),
    'toleranciaMinutos': toleranciaMinutos,
    'porcentajeMinimo': porcentajeMinimo,
  };
}

/// Días de la semana del contrato (sin tilde; se distinguen mayúsculas).
enum DiaSemana {
  lunes('Lunes', 'Lunes'),
  martes('Martes', 'Martes'),
  miercoles('Miercoles', 'Miércoles'),
  jueves('Jueves', 'Jueves'),
  viernes('Viernes', 'Viernes'),
  sabado('Sabado', 'Sábado'),
  domingo('Domingo', 'Domingo');

  const DiaSemana(this.valorApi, this.etiqueta);
  final String valorApi;
  final String etiqueta;
}

/// Cuerpo de `POST /api/asignaturas/{id}/sesiones/recurrentes`.
class DatosRecurrencia {
  const DatosRecurrencia({
    required this.titulo,
    required this.fechaInicio,
    required this.fechaFin,
    required this.dias,
    required this.horaInicio,
    required this.duracionMinutos,
    this.toleranciaMinutos,
    this.porcentajeMinimo,
  });

  final String titulo;

  /// `yyyy-MM-dd`.
  final String fechaInicio;
  final String fechaFin;
  final List<DiaSemana> dias;

  /// `HH:mm`, hora de la zona académica (America/Tegucigalpa).
  final String horaInicio;
  final int duracionMinutos;
  final int? toleranciaMinutos;
  final double? porcentajeMinimo;

  Map<String, dynamic> toJson() => {
    'titulo': titulo,
    'fechaInicio': fechaInicio,
    'fechaFin': fechaFin,
    'diasSemana': [for (final d in dias) d.valorApi],
    'horaInicio': horaInicio,
    'duracionMinutos': duracionMinutos,
    'toleranciaMinutos': toleranciaMinutos,
    'porcentajeMinimo': porcentajeMinimo,
  };
}

/// `AuditoriaSesionDto` (sin el detalle JSON).
class AuditoriaSesion {
  const AuditoriaSesion({
    required this.id,
    required this.accion,
    required this.usuarioNombre,
    required this.fechaUtc,
  });

  final int id;
  final String accion;
  final String usuarioNombre;
  final DateTime fechaUtc;

  factory AuditoriaSesion.fromJson(Map<String, dynamic> j) => AuditoriaSesion(
    id: entero(j['id']),
    accion: texto(j['accion']),
    usuarioNombre: j['usuario'] is Map
        ? texto((j['usuario'] as Map)['nombreCompleto'])
        : '',
    fechaUtc: utc(j['fechaUtc']),
  );
}

/// `ParametrosAsistenciaDto`.
class ParametrosAsistencia {
  const ParametrosAsistencia({
    required this.toleranciaMinutos,
    required this.porcentajeMinimo,
  });

  final int toleranciaMinutos;
  final double porcentajeMinimo;

  factory ParametrosAsistencia.fromJson(Map<String, dynamic> j) =>
      ParametrosAsistencia(
        toleranciaMinutos: entero(j['toleranciaMinutosPredeterminada']),
        porcentajeMinimo: decimal(j['porcentajeMinimoPredeterminado']),
      );

  Map<String, dynamic> toJson() => {
    'toleranciaMinutosPredeterminada': toleranciaMinutos,
    'porcentajeMinimoPredeterminado': porcentajeMinimo,
  };
}

/// Estudiante con matrícula (`MatriculaDto`), para el selector de vinculación.
class MatriculaAsignatura {
  const MatriculaAsignatura({
    required this.estudianteId,
    required this.numeroCuenta,
    required this.nombreCompleto,
  });

  final int estudianteId;
  final String numeroCuenta;
  final String nombreCompleto;

  factory MatriculaAsignatura.fromJson(Map<String, dynamic> j) =>
      MatriculaAsignatura(
        estudianteId: entero(j['estudianteId']),
        numeroCuenta: texto(j['numeroCuenta']),
        nombreCompleto: texto(j['nombreCompleto']),
      );
}
