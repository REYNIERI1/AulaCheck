import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/error_app.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/estados.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../../sesiones/presentation/providers_sesiones.dart';
import '../data/reportes_repository.dart';
import '../domain/modelos_reportes.dart';
import 'providers_reportes.dart';
import 'widgets_reportes.dart';

/// Historial de un estudiante en una asignatura (Docente y Administrador):
/// indicadores, registros con explicación y exportación CSV.
class HistorialEstudianteScreen extends ConsumerWidget {
  const HistorialEstudianteScreen({
    super.key,
    required this.asignaturaId,
    required this.estudianteId,
  });

  final int asignaturaId;
  final int estudianteId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final arg = (estudianteId: estudianteId, asignaturaId: asignaturaId);
    final historial = ref.watch(historialEstudianteProvider(arg));
    final prefijo = ref.watch(prefijoRolProvider);
    // 404: el estudiante no existe o no tiene filas en las asignaturas del docente.
    final sinRegistros =
        historial.hasError &&
        !historial.isLoading &&
        historial.error is ErrorNoEncontrado;

    return Scaffold(
      key: const Key('historial_estudiante'),
      appBar: AppBar(
        leading: BotonVolver(respaldo: '$prefijo/asignaturas/$asignaturaId'),
        title: Text(historial.value?.nombreCompleto ?? TR.historial),
      ),
      body: sinRegistros
          ? RefreshIndicator(
              onRefresh: () =>
                  ref.refresh(historialEstudianteProvider(arg).future),
              child: ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                children: const [
                  EstadoVacio(
                    key: Key('historial_sin_registros'),
                    mensaje: TR.historialSinRegistros,
                    icono: Icons.person_search_outlined,
                  ),
                ],
              ),
            )
          : ListaAsync<HistorialEstudiante>(
              key: const Key('historial_lista'),
              valor: historial,
              onRefrescar: () =>
                  ref.refresh(historialEstudianteProvider(arg).future),
              onReintentar: () =>
                  ref.invalidate(historialEstudianteProvider(arg)),
              esVacio: (_) => false,
              mensajeVacio: '',
              construir: (h) {
                final i =
                    h.porAsignatura[asignaturaId] ??
                    h.porAsignatura.values.firstOrNull;
                return [
                  Card(
                    key: const Key('historial_indicadores'),
                    child: Padding(
                      padding: const EdgeInsets.all(16),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            h.nombreCompleto,
                            style: Theme.of(context).textTheme.titleMedium,
                          ),
                          Text(h.numeroCuenta),
                          const SizedBox(height: 8),
                          if (i != null) BloqueIndicadores(i),
                        ],
                      ),
                    ),
                  ),
                  BotonExportarCsv(
                    key: const Key('historial_exportar'),
                    path: ReportesRepository.csvHistorial(estudianteId),
                    query: {'asignaturaId': asignaturaId},
                    nombrePorDefecto:
                        'historial-asistencia-estudiante-$estudianteId.csv',
                  ),
                  const TituloSeccion(TR.registrosTitulo),
                  if (h.registros.isEmpty)
                    const Padding(
                      padding: EdgeInsets.all(16),
                      child: Text(TR.sinRegistros, key: Key('historial_vacio')),
                    ),
                  for (final r in h.registros) TarjetaRegistro(r),
                ];
              },
            ),
    );
  }
}
