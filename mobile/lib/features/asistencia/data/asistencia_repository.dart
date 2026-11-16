import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_base.dart';
import '../../../core/network/api_cliente.dart';
import '../domain/modelos_asistencia.dart';

/// Motor de asistencia y ajustes manuales (contrato, Fase 8).
class AsistenciaRepository extends ApiBase {
  AsistenciaRepository(super.dio);

  String _base(int sesionId) => '/api/sesiones/$sesionId/asistencia';

  Future<AsistenciaSesion> vistaPrevia(int sesionId) => get(
    '${_base(sesionId)}/vista-previa',
    (d) => AsistenciaSesion.fromJson(ApiBase.mapa(d)),
  );

  Future<AsistenciaSesion> procesar(
    int sesionId, {
    bool confirmarSesionCorta = false,
  }) => post(
    '${_base(sesionId)}/procesar',
    (d) => AsistenciaSesion.fromJson(ApiBase.mapa(d)),
    data: {if (confirmarSesionCorta) 'confirmarSesionCorta': true},
  );

  Future<ResultadoRecalculo> recalcular(int sesionId) => post(
    '${_base(sesionId)}/recalcular',
    (d) => ResultadoRecalculo.fromJson(ApiBase.mapa(d)),
  );

  /// Lista + resumen de una sesión Procesada.
  Future<AsistenciaSesion> asistencia(int sesionId) async {
    final r = await Future.wait<Object>([
      get(
        _base(sesionId),
        (d) => ApiBase.lista(d).map(FilaAsistencia.fromJson).toList(),
      ),
      get(
        '${_base(sesionId)}/resumen',
        (d) => ResumenAsistencia.fromJson(ApiBase.mapa(d)),
      ),
    ]);
    return AsistenciaSesion(
      filas: r[0] as List<FilaAsistencia>,
      resumen: r[1] as ResumenAsistencia,
    );
  }

  Future<FilaAsistencia> ajustar(
    int sesionId,
    int estudianteId, {
    required String estado,
    required String motivo,
  }) => pedir(
    'PATCH',
    '${_base(sesionId)}/$estudianteId',
    (d) => FilaAsistencia.fromJson(ApiBase.mapa(d)),
    data: {'estado': estado, 'motivo': motivo},
  );

  Future<List<AjusteAsistencia>> ajustes(int sesionId, int estudianteId) => get(
    '${_base(sesionId)}/$estudianteId/ajustes',
    (d) => ApiBase.lista(d).map(AjusteAsistencia.fromJson).toList(),
  );
}

final asistenciaRepositoryProvider = Provider<AsistenciaRepository>(
  (ref) => AsistenciaRepository(ref.watch(dioProvider)),
);
