import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_base.dart';
import '../../../core/network/api_cliente.dart';
import '../domain/modelos_sesiones.dart';

/// Asignaturas, sesiones, auditoría y parámetros (contrato, fases 4 y 6).
class SesionesRepository extends ApiBase {
  SesionesRepository(super.dio);

  static const tamanoPagina = 20;

  /// Todas las asignaturas visibles para el usuario (Administrador: todas).
  Future<List<Asignatura>> asignaturas() async {
    final todas = <Asignatura>[];
    var pagina = 1;
    while (true) {
      final r = await get(
        '/api/asignaturas',
        ApiBase.mapa,
        query: {'pagina': pagina, 'tamano': 100},
      );
      final items = listaJson(r['items']).map(Asignatura.fromJson).toList();
      todas.addAll(items);
      if (items.isEmpty || todas.length >= entero(r['total']) || pagina >= 20) {
        return todas;
      }
      pagina++;
    }
  }

  Future<Asignatura> asignatura(int id) =>
      get('/api/asignaturas/$id', (d) => Asignatura.fromJson(ApiBase.mapa(d)));

  Future<PaginaSesiones> sesiones({
    required int asignaturaId,
    String? estado,
    int pagina = 1,
  }) => get(
    '/api/sesiones',
    (d) => PaginaSesiones.fromJson(ApiBase.mapa(d)),
    query: {
      'asignaturaId': asignaturaId,
      'estado': ?estado,
      'pagina': pagina,
      'tamano': tamanoPagina,
    },
  );

  Future<SesionClase> sesion(int id) =>
      get('/api/sesiones/$id', (d) => SesionClase.fromJson(ApiBase.mapa(d)));

  Future<SesionClase> crear(int asignaturaId, DatosSesion datos) => post(
    '/api/asignaturas/$asignaturaId/sesiones',
    (d) => SesionClase.fromJson(ApiBase.mapa(d)),
    data: datos.toJson(),
  );

  /// Devuelve cuántas sesiones se crearon (`total`).
  Future<int> crearRecurrentes(int asignaturaId, DatosRecurrencia datos) =>
      post(
        '/api/asignaturas/$asignaturaId/sesiones/recurrentes',
        (d) => entero(ApiBase.mapa(d)['total']),
        data: datos.toJson(),
      );

  Future<SesionClase> editar(int id, DatosSesion datos) => pedir(
    'PUT',
    '/api/sesiones/$id',
    (d) => SesionClase.fromJson(ApiBase.mapa(d)),
    data: datos.toJson(),
  );

  Future<SesionClase> _transicion(int id, String accion, {Object? data}) =>
      post(
        '/api/sesiones/$id/$accion',
        (d) => SesionClase.fromJson(ApiBase.mapa(d)),
        data: data,
      );

  Future<SesionClase> iniciar(int id) => _transicion(id, 'iniciar');
  Future<SesionClase> finalizar(int id) => _transicion(id, 'finalizar');
  Future<SesionClase> cancelar(int id, {String? motivo}) => _transicion(
    id,
    'cancelar',
    data: {'motivo': (motivo == null || motivo.isEmpty) ? null : motivo},
  );

  Future<List<AuditoriaSesion>> auditoria(int sesionId) => get(
    '/api/sesiones/$sesionId/auditoria',
    (d) => ApiBase.lista(d).map(AuditoriaSesion.fromJson).toList(),
  );

  Future<ParametrosAsistencia> parametros(int asignaturaId) => get(
    '/api/asignaturas/$asignaturaId/parametros-asistencia',
    (d) => ParametrosAsistencia.fromJson(ApiBase.mapa(d)),
  );

  Future<ParametrosAsistencia> guardarParametros(
    int asignaturaId,
    ParametrosAsistencia p,
  ) => pedir(
    'PUT',
    '/api/asignaturas/$asignaturaId/parametros-asistencia',
    (d) => ParametrosAsistencia.fromJson(ApiBase.mapa(d)),
    data: p.toJson(),
  );

  /// Estudiantes con matrícula Activa (selector de vinculación).
  Future<List<MatriculaAsignatura>> matriculasActivas(int asignaturaId) => get(
    '/api/asignaturas/$asignaturaId/matriculas',
    (d) => ApiBase.lista(d).map(MatriculaAsignatura.fromJson).toList(),
    query: {'estado': 'Activa'},
  );
}

final sesionesRepositoryProvider = Provider<SesionesRepository>(
  (ref) => SesionesRepository(ref.watch(dioProvider)),
);
