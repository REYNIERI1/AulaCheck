import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_base.dart';
import '../../../core/network/api_cliente.dart';
import '../../../core/network/error_app.dart';
import '../domain/modelos_zoom.dart';

/// Reunión simulada, simulador de Zoom y participaciones (contrato, Fase 7).
/// No existe ninguna conexión real con Zoom: todo pasa por la API de AulaCheck.
class ZoomRepository extends ApiBase {
  ZoomRepository(super.dio);

  ResultadoIngesta _ingesta(Object? d) =>
      ResultadoIngesta.fromJson(ApiBase.mapa(d));

  /// La reunión simulada de la sesión, o `null` si aún no existe (404).
  Future<ReunionSimulada?> reunion(int sesionId) async {
    try {
      return await get(
        '/api/sesiones/$sesionId/reunion',
        (d) => ReunionSimulada.fromJson(ApiBase.mapa(d)),
      );
    } on ErrorNoEncontrado {
      return null;
    }
  }

  Future<ReunionSimulada> crearReunion(int sesionId) => post(
    '/api/sesiones/$sesionId/reunion',
    (d) => ReunionSimulada.fromJson(ApiBase.mapa(d)),
    data: const <String, dynamic>{},
  );

  Future<List<EscenarioZoom>> escenarios() => get(
    '/api/simulador/zoom/escenarios',
    (d) => ApiBase.lista(d).map(EscenarioZoom.fromJson).toList(),
  );

  Future<ResultadoIngesta> ejecutarEscenario(int sesionId, String nombre) =>
      post(
        '/api/sesiones/$sesionId/simulador/zoom/escenarios/'
        '${Uri.encodeComponent(nombre)}',
        _ingesta,
        data: const {'modo': 'Escalado'},
      );

  Future<ResultadoIngesta> generarAleatorio(
    int sesionId,
    ParametrosAleatorio p,
  ) => post(
    '/api/sesiones/$sesionId/simulador/zoom/aleatorio',
    _ingesta,
    data: p.toJson(),
  );

  Future<List<ParticipacionEstudiante>> participaciones(int sesionId) => get(
    '/api/sesiones/$sesionId/participaciones',
    (d) => ApiBase.lista(d).map(ParticipacionEstudiante.fromJson).toList(),
  );

  Future<List<ParticipanteNoIdentificado>> noIdentificados(int sesionId) => get(
    '/api/sesiones/$sesionId/participantes-no-identificados',
    (d) => ApiBase.lista(d).map(ParticipanteNoIdentificado.fromJson).toList(),
  );

  Future<ResultadoIngesta> vincular(
    int sesionId,
    String idParticipante,
    int estudianteId,
  ) => post(
    '/api/sesiones/$sesionId/participantes-no-identificados/'
    '${Uri.encodeComponent(idParticipante)}/vincular',
    _ingesta,
    data: {'estudianteId': estudianteId},
  );

  Future<List<EventoLineaTiempo>> lineaTiempo(int sesionId) => get(
    '/api/sesiones/$sesionId/linea-tiempo',
    (d) => ApiBase.lista(d).map(EventoLineaTiempo.fromJson).toList(),
  );

  /// Crea la reunión REAL (Jitsi) de la sesión; solo el docente de la asignatura.
  Future<ReunionSimulada> crearReunionJitsi(int sesionId) => post(
    '/api/sesiones/$sesionId/reunion/jitsi',
    (d) => ReunionSimulada.fromJson(ApiBase.mapa(d)),
    data: const <String, dynamic>{},
  );

  /// Enlace de ingreso a la reunión real (docente: moderador; estudiante: si la
  /// sesión está En curso). El token viaja solo hacia el navegador/app de Jitsi.
  Future<EnlaceReunion> enlaceJitsi(int sesionId) => post(
    '/api/sesiones/$sesionId/reunion/jitsi/unirse',
    (d) => EnlaceReunion.fromJson(ApiBase.mapa(d)),
    data: const <String, dynamic>{},
  );

  /// Sesiones En curso con reunión real de las asignaturas del estudiante.
  Future<List<SesionEnCursoEstudiante>> sesionesEnCurso() => get(
    '/api/estudiantes/me/sesiones-en-curso',
    (d) => ApiBase.lista(d).map(SesionEnCursoEstudiante.fromJson).toList(),
  );
}

final zoomRepositoryProvider = Provider<ZoomRepository>(
  (ref) => ZoomRepository(ref.watch(dioProvider)),
);
