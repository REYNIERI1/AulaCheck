import '../../sesiones/domain/modelos_sesiones.dart';

/// `ReunionDto`. Por omisión es una reunión SIMULADA (ZoomSimulator); `simulada` es
/// `false` en las reuniones reales de Jitsi (JitsiJaaS).
class ReunionSimulada {
  const ReunionSimulada({
    required this.id,
    required this.proveedor,
    required this.idReunionExterna,
    required this.eventos,
    this.simulada = true,
  });

  final int id;
  final String proveedor;
  final String idReunionExterna;
  final int eventos;
  final bool simulada;

  factory ReunionSimulada.fromJson(Map<String, dynamic> j) => ReunionSimulada(
    id: entero(j['id']),
    proveedor: texto(j['proveedor']),
    idReunionExterna: texto(j['idReunionExterna']),
    eventos: entero(j['eventos']),
    simulada: j['simulada'] != false,
  );
}

/// `EscenarioDto` del simulador.
class EscenarioZoom {
  const EscenarioZoom({
    required this.nombre,
    required this.descripcion,
    required this.participantes,
    required this.eventos,
  });

  final String nombre;
  final String descripcion;
  final int participantes;
  final int eventos;

  factory EscenarioZoom.fromJson(Map<String, dynamic> j) => EscenarioZoom(
    nombre: texto(j['nombre']),
    descripcion: texto(j['descripcion']),
    participantes: entero(j['participantes']),
    eventos: entero(j['eventos']),
  );
}

/// Parámetros del generador aleatorio (límites del contrato).
class ParametrosAleatorio {
  const ParametrosAleatorio({
    required this.semilla,
    required this.participantes,
    required this.porcentajeNoIdentificados,
    required this.reconexionesMaximas,
  });

  final int semilla;
  final int participantes; // 1–60
  final int porcentajeNoIdentificados; // 0–50
  final int reconexionesMaximas; // 0–5

  Map<String, dynamic> toJson() => {
    'semilla': semilla,
    'participantes': participantes,
    'porcentajeNoIdentificados': porcentajeNoIdentificados,
    'reconexionesMaximas': reconexionesMaximas,
    'modo': 'Escalado',
  };
}

class AnomaliaIngesta {
  const AnomaliaIngesta({required this.codigo, required this.idParticipante});
  final String codigo;
  final String idParticipante;

  factory AnomaliaIngesta.fromJson(Map<String, dynamic> j) => AnomaliaIngesta(
    codigo: texto(j['codigo']),
    idParticipante: texto(j['idParticipante']),
  );
}

/// `IngestaResultadoDto`.
class ResultadoIngesta {
  const ResultadoIngesta({
    required this.recibidos,
    required this.nuevos,
    required this.duplicados,
    required this.aceptados,
    required this.rechazados,
    required this.anomalias,
    required this.participacionesCreadas,
    required this.participacionesActualizadas,
    required this.participacionesEliminadas,
    required this.participacionesSinCambios,
    required this.noIdentificados,
    required this.participantesOmitidos,
  });

  final int recibidos;
  final int nuevos;
  final int duplicados;
  final int aceptados;
  final int rechazados;
  final List<AnomaliaIngesta> anomalias;
  final int participacionesCreadas;
  final int participacionesActualizadas;
  final int participacionesEliminadas;
  final int participacionesSinCambios;
  final int noIdentificados;
  final int participantesOmitidos;

  factory ResultadoIngesta.fromJson(Map<String, dynamic> j) {
    final p = j['participaciones'] is Map
        ? j['participaciones'] as Map
        : const {};
    return ResultadoIngesta(
      recibidos: entero(j['recibidos']),
      nuevos: entero(j['nuevos']),
      duplicados: entero(j['duplicados']),
      aceptados: entero(j['aceptados']),
      rechazados: entero(j['rechazados']),
      anomalias: listaJson(j['anomalias'])
          .map(AnomaliaIngesta.fromJson)
          .toList(),
      participacionesCreadas: entero(p['creadas']),
      participacionesActualizadas: entero(p['actualizadas']),
      participacionesEliminadas: entero(p['eliminadas']),
      participacionesSinCambios: entero(p['sinCambios']),
      noIdentificados: entero(j['noIdentificados']),
      participantesOmitidos: entero(j['participantesOmitidos']),
    );
  }
}

class IntervaloConexion {
  const IntervaloConexion({required this.entradaUtc, required this.salidaUtc});
  final DateTime entradaUtc;
  final DateTime? salidaUtc;

  factory IntervaloConexion.fromJson(Map<String, dynamic> j) =>
      IntervaloConexion(
        entradaUtc: utc(j['entradaUtc']),
        salidaUtc: utcONull(j['salidaUtc']),
      );
}

/// `ParticipacionEstudianteDto`.
class ParticipacionEstudiante {
  const ParticipacionEstudiante({
    required this.estudianteId,
    required this.numeroCuenta,
    required this.nombreCompleto,
    required this.intervalos,
    required this.reconexiones,
    required this.minutosConectadoBruto,
  });

  final int estudianteId;
  final String numeroCuenta;
  final String nombreCompleto;
  final List<IntervaloConexion> intervalos;
  final int reconexiones;
  final double minutosConectadoBruto;

  factory ParticipacionEstudiante.fromJson(Map<String, dynamic> j) =>
      ParticipacionEstudiante(
        estudianteId: entero(j['estudianteId']),
        numeroCuenta: texto(j['numeroCuenta']),
        nombreCompleto: texto(j['nombreCompleto']),
        intervalos: listaJson(j['intervalos'])
            .map(IntervaloConexion.fromJson)
            .toList(),
        reconexiones: entero(j['reconexiones']),
        minutosConectadoBruto: decimal(j['minutosConectadoBruto']),
      );
}

/// `ParticipanteNoIdentificadoDto`.
class ParticipanteNoIdentificado {
  const ParticipanteNoIdentificado({
    required this.idParticipanteExterno,
    required this.nombreMostrado,
    required this.email,
    required this.eventos,
    required this.primerEventoUtc,
  });

  final String idParticipanteExterno;
  final String nombreMostrado;
  final String? email;
  final int eventos;
  final DateTime? primerEventoUtc;

  factory ParticipanteNoIdentificado.fromJson(Map<String, dynamic> j) =>
      ParticipanteNoIdentificado(
        idParticipanteExterno: texto(j['idParticipanteExterno']),
        nombreMostrado: texto(j['nombreMostrado']),
        email: j['email'] as String?,
        eventos: entero(j['eventos']),
        primerEventoUtc: utcONull(j['primerEventoUtc']),
      );
}

/// `EventoLineaTiempoDto`.
class EventoLineaTiempo {
  const EventoLineaTiempo({
    required this.id,
    required this.ocurridoEnUtc,
    required this.tipo,
    required this.nombreMostrado,
    required this.identificado,
    required this.resultado,
    required this.anomalia,
  });

  final int id;
  final DateTime ocurridoEnUtc;

  /// `Ingreso` | `Salida`.
  final String tipo;
  final String nombreMostrado;
  final bool identificado;

  /// `Aceptado` | `Rechazado`.
  final String resultado;
  final String? anomalia;

  factory EventoLineaTiempo.fromJson(Map<String, dynamic> j) =>
      EventoLineaTiempo(
        id: entero(j['id']),
        ocurridoEnUtc: utc(j['ocurridoEnUtc']),
        tipo: texto(j['tipo']),
        nombreMostrado: texto(j['nombreMostrado']),
        identificado: j['estudianteId'] != null,
        resultado: texto(j['resultado']),
        anomalia: j['anomalia'] as String?,
      );
}

/// Enlace de ingreso a la reunión real (Jitsi). `url` lleva un JWT de vigencia
/// corta: no se muestra ni se guarda.
class EnlaceReunion {
  const EnlaceReunion({
    required this.url,
    required this.sala,
    required this.moderador,
  });

  final String url;
  final String sala;
  final bool moderador;

  factory EnlaceReunion.fromJson(Map<String, dynamic> j) => EnlaceReunion(
    url: texto(j['url']),
    sala: texto(j['sala']),
    moderador: j['moderador'] == true,
  );
}

/// Sesión En curso del estudiante con reunión real (botón "Unirme").
class SesionEnCursoEstudiante {
  const SesionEnCursoEstudiante({
    required this.sesionId,
    required this.codigoAsignatura,
    required this.nombreAsignatura,
    required this.titulo,
  });

  final int sesionId;
  final String codigoAsignatura;
  final String nombreAsignatura;
  final String titulo;

  factory SesionEnCursoEstudiante.fromJson(Map<String, dynamic> j) =>
      SesionEnCursoEstudiante(
        sesionId: entero(j['sesionId']),
        codigoAsignatura: texto(j['codigoAsignatura']),
        nombreAsignatura: texto(j['nombreAsignatura']),
        titulo: texto(j['titulo']),
      );
}
