import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../../reportes/data/reportes_repository.dart';
import '../../reportes/presentation/widgets_reportes.dart';
import '../../sesiones/domain/modelos_sesiones.dart';
import '../../sesiones/presentation/providers_sesiones.dart';
import '../domain/modelos_asistencia.dart';
import 'acciones_asistencia.dart';
import 'dialogos_asistencia.dart';
import 'providers_asistencia.dart';

/// Asistencia de una sesión: vista previa (Finalizada) o lista con ajustes
/// manuales (Procesada).
class AsistenciaScreen extends ConsumerStatefulWidget {
  const AsistenciaScreen({super.key, required this.sesionId});
  final int sesionId;

  @override
  ConsumerState<AsistenciaScreen> createState() => _AsistenciaScreenState();
}

class _AsistenciaScreenState extends ConsumerState<AsistenciaScreen> {
  bool _ocupado = false;
  int get _id => widget.sesionId;

  Future<void> _conBloqueo(Future<void> Function() accion) async {
    if (_ocupado) return;
    setState(() => _ocupado = true);
    try {
      await accion();
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _refrescar() {
    ref.invalidate(vistaPreviaProvider(_id));
    ref.invalidate(asistenciaProvider(_id));
    return ref.refresh(sesionProvider(_id).future);
  }

  @override
  Widget build(BuildContext context) {
    final prefijo = ref.watch(prefijoRolProvider);
    return Scaffold(
      key: const Key('asistencia'),
      appBar: AppBar(
        leading: BotonVolver(respaldo: '$prefijo/sesiones/$_id'),
        title: const Text(TD.asistencia),
      ),
      body: ListaAsync<SesionClase>(
        key: const Key('asistencia_lista'),
        valor: ref.watch(sesionProvider(_id)),
        onRefrescar: _refrescar,
        onReintentar: () => ref.invalidate(sesionProvider(_id)),
        esVacio: (_) => false,
        mensajeVacio: '',
        encabezado: const [
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
        ],
        construir: (s) => switch (s.estado) {
          EstadoSesionClase.finalizada => [
            _VistaPrevia(
              sesion: s,
              ocupado: _ocupado,
              onProcesar: () =>
                  _conBloqueo(() => procesarAsistencia(context, ref, s)),
            ),
          ],
          EstadoSesionClase.procesada => [
            _Procesada(
              sesion: s,
              ocupado: _ocupado,
              onRecalcular: () =>
                  _conBloqueo(() => recalcularAsistencia(context, ref, s)),
            ),
          ],
          _ => const [
            Padding(
              padding: EdgeInsets.all(16),
              child: Text(
                TD.noDisponibleAsistencia,
                key: Key('asistencia_no_disponible'),
              ),
            ),
          ],
        },
      ),
    );
  }
}

class _VistaPrevia extends ConsumerWidget {
  const _VistaPrevia({
    required this.sesion,
    required this.ocupado,
    required this.onProcesar,
  });

  final SesionClase sesion;
  final bool ocupado;
  final VoidCallback onProcesar;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final tema = Theme.of(context);
    return SeccionAsync<AsistenciaSesion>(
      nombre: 'vista_previa',
      valor: ref.watch(vistaPreviaProvider(sesion.id)),
      onReintentar: () => ref.invalidate(vistaPreviaProvider(sesion.id)),
      construir: (a) => Column(
        key: const Key('vista_previa'),
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const TituloSeccion(TD.vistaPreviaTitulo),
          if (a.margenPendiente)
            Container(
              key: const Key('advertencia_margen'),
              margin: const EdgeInsets.symmetric(vertical: 8),
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: tema.colorScheme.tertiaryContainer,
                borderRadius: BorderRadius.circular(12),
              ),
              child: IconoTexto(
                icono: Icons.hourglass_top,
                texto: TD.advertenciaMargen,
                color: tema.colorScheme.onTertiaryContainer,
                estilo: TextStyle(color: tema.colorScheme.onTertiaryContainer),
              ),
            ),
          ResumenAsistenciaSesion(a.resumen),
          BotonAccion(
            key: const Key('asistencia_procesar'),
            texto: TD.procesar,
            icono: Icons.fact_check,
            primario: true,
            onPressed: ocupado ? null : onProcesar,
          ),
          if (a.filas.isEmpty)
            const Padding(
              padding: EdgeInsets.all(16),
              child: Text(TD.sinFilas, key: Key('asistencia_sin_filas')),
            ),
          for (final f in a.filas) TarjetaFilaAsistencia(f),
        ],
      ),
    );
  }
}

class _Procesada extends ConsumerWidget {
  const _Procesada({
    required this.sesion,
    required this.ocupado,
    required this.onRecalcular,
  });

  final SesionClase sesion;
  final bool ocupado;
  final VoidCallback onRecalcular;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return SeccionAsync<AsistenciaSesion>(
      nombre: 'asistencia',
      valor: ref.watch(asistenciaProvider(sesion.id)),
      onReintentar: () => ref.invalidate(asistenciaProvider(sesion.id)),
      construir: (a) => Column(
        key: const Key('asistencia_procesada'),
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          ResumenAsistenciaSesion(a.resumen),
          BotonAccion(
            key: const Key('asistencia_recalcular'),
            texto: TD.recalcular,
            icono: Icons.refresh,
            onPressed: ocupado ? null : onRecalcular,
          ),
          // Fase 12: CSV de la sesión (solo Procesada).
          BotonExportarCsv(
            key: const Key('asistencia_exportar'),
            path: ReportesRepository.csvSesion(sesion.id),
            nombrePorDefecto: 'asistencia-sesion-${sesion.id}.csv',
          ),
          if (a.filas.isEmpty)
            const Padding(
              padding: EdgeInsets.all(16),
              child: Text(TD.sinFilas, key: Key('asistencia_sin_filas')),
            ),
          for (final f in a.filas)
            TarjetaFilaAsistencia(
              f,
              onAjustar: ocupado
                  ? null
                  : () async {
                      final ok = await ajustarAsistencia(
                        context,
                        sesionId: sesion.id,
                        fila: f,
                      );
                      if (ok && context.mounted) {
                        invalidarSesion(
                          ref,
                          sesionId: sesion.id,
                          asignaturaId: sesion.asignaturaId,
                        );
                        avisar(context, TD.asistenciaAjustada);
                      }
                    },
              onHistorial: () => mostrarHistorialAjustes(
                context,
                sesionId: sesion.id,
                fila: f,
              ),
            ),
        ],
      ),
    );
  }
}

/// Totales por estado y % de asistencia.
class ResumenAsistenciaSesion extends StatelessWidget {
  const ResumenAsistenciaSesion(this.r, {super.key});
  final ResumenAsistencia r;

  @override
  Widget build(BuildContext context) {
    return Card(
      key: const Key('asistencia_resumen'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Semantics(
              header: true,
              child: Text(
                TD.resumen,
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
            const SizedBox(height: 8),
            Wrap(
              spacing: 16,
              runSpacing: 4,
              children: [
                ConteoEstado(
                  estado: EstadoAsistencia.presente,
                  cantidad: r.presentes,
                ),
                ConteoEstado(
                  estado: EstadoAsistencia.tarde,
                  cantidad: r.tardes,
                ),
                ConteoEstado(
                  estado: EstadoAsistencia.ausente,
                  cantidad: r.ausentes,
                ),
                ConteoEstado(
                  estado: EstadoAsistencia.justificado,
                  cantidad: r.justificados,
                ),
              ],
            ),
            const SizedBox(height: 8),
            DatoEtiquetado(TD.total, '${r.total}'),
            DatoEtiquetado(
              TD.porcentajeAsistencia,
              formatearPorcentaje(r.porcentajeAsistencia),
            ),
            DatoEtiquetado(
              TD.conJustificados,
              formatearPorcentaje(r.porcentajeAsistenciaConJustificados),
            ),
            DatoEtiquetado(
              'Duración real',
              '${formatearNumero(r.duracionRealMinutos)} min',
            ),
            DatoEtiquetado(
              'Tolerancia / mínimo',
              '${r.toleranciaMinutos} min / '
                  '${formatearPorcentaje(r.porcentajeMinimo)}',
            ),
          ],
        ),
      ),
    );
  }
}

/// Fila de asistencia: estado (color + ícono), métricas, marca de ajuste
/// manual y la explicación del cálculo.
class TarjetaFilaAsistencia extends StatelessWidget {
  const TarjetaFilaAsistencia(
    this.f, {
    super.key,
    this.onAjustar,
    this.onHistorial,
  });

  final FilaAsistencia f;
  final VoidCallback? onAjustar;
  final VoidCallback? onHistorial;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final e = f.estado;
    final color = e?.colorEn(context) ?? tema.colorScheme.onSurface;
    return Card(
      key: Key('asistencia_${f.estudianteId}'),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(f.nombreCompleto, style: tema.textTheme.titleSmall),
            Text(f.numeroCuenta),
            const SizedBox(height: 4),
            Wrap(
              spacing: 16,
              runSpacing: 4,
              children: [
                Semantics(
                  label: 'Estado: ${e?.etiqueta ?? f.estadoApi}',
                  excludeSemantics: true,
                  child: IconoTexto(
                    key: Key('asistencia_estado_${f.estudianteId}'),
                    icono: e?.icono ?? Icons.help_outline,
                    texto: e?.etiqueta ?? f.estadoApi,
                    color: color,
                    estilo: TextStyle(
                      color: color,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                if (f.esAjusteManual)
                  IconoTexto(
                    key: Key('ajuste_manual_${f.estudianteId}'),
                    icono: Icons.edit_note,
                    texto: TD.ajusteManual,
                  ),
              ],
            ),
            const SizedBox(height: 4),
            Text(
              'Conexión: ${formatearPorcentaje(f.porcentajeConexion)} · '
              '${formatearNumero(f.minutosConectado)} min · '
              'Reconexiones: ${f.numeroReconexiones}',
            ),
            if (f.explicacion.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(
                  f.explicacion,
                  key: Key('explicacion_${f.estudianteId}'),
                  style: tema.textTheme.bodySmall?.copyWith(
                    color: tema.colorScheme.onSurfaceVariant,
                  ),
                ),
              ),
            if (onAjustar != null || onHistorial != null)
              Wrap(
                spacing: 8,
                children: [
                  TextButton.icon(
                    key: Key('ajustar_${f.estudianteId}'),
                    onPressed: onAjustar,
                    icon: const Icon(Icons.edit),
                    label: const Text(TD.ajustar),
                  ),
                  TextButton.icon(
                    key: Key('historial_${f.estudianteId}'),
                    onPressed: onHistorial,
                    icon: const Icon(Icons.history),
                    label: const Text(TD.historial),
                  ),
                ],
              ),
          ],
        ),
      ),
    );
  }
}
