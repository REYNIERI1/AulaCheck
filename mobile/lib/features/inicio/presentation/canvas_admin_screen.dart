import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/config/textos.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../domain/modelos_inicio.dart';
import 'comunes_inicio.dart';
import 'providers_inicio.dart';

/// Última ejecución de la sincronización con el simulador de Canvas (solo lectura).
class CanvasAdminScreen extends ConsumerWidget {
  const CanvasAdminScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final sync = ref.watch(ultimaSincronizacionProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(Textos.sincronizacionCanvas)),
      body: ListaAsync<SincronizacionCanvas?>(
        key: const Key('canvas_admin'),
        valor: sync,
        onRefrescar: () => ref.refresh(ultimaSincronizacionProvider.future),
        onReintentar: () => ref.invalidate(ultimaSincronizacionProvider),
        esVacio: (s) => s == null,
        mensajeVacio: Textos.sinSincronizaciones,
        encabezado: const [
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
          Padding(
            padding: EdgeInsets.symmetric(vertical: 8),
            child: Text(Textos.gestionPendiente),
          ),
        ],
        construir: (s) => [_DetalleSincronizacion(s!)],
      ),
    );
  }
}

class _DetalleSincronizacion extends StatelessWidget {
  const _DetalleSincronizacion(this.s);
  final SincronizacionCanvas s;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final (icono, color) = switch (s.resultado) {
      'Exitosa' => (Icons.check_circle, Paleta.verde),
      'Fallida' => (Icons.error, tema.colorScheme.error),
      _ => (Icons.hourglass_top, tema.colorScheme.tertiary),
    };
    return Card(
      key: const Key('sincronizacion_detalle'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            TituloSeccion(Textos.ultimaEjecucion),
            Row(
              children: [
                Icon(icono, color: color, semanticLabel: s.resultado),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(s.resultado, style: tema.textTheme.titleMedium),
                ),
              ],
            ),
            const SizedBox(height: 8),
            Text('Periodo: ${s.periodo}'),
            Text('Proveedor: ${s.proveedor}'),
            if (s.inicioUtc != null)
              Text('Inicio: ${formatearFechaHora(s.inicioUtc!)}'),
            if (s.finUtc != null) Text('Fin: ${formatearFechaHora(s.finUtc!)}'),
            const SizedBox(height: 8),
            for (final e in s.resumen.entries)
              Text(
                '${_capitalizar(e.key)}: '
                '${e.value.entries.map((c) => '${c.key} ${c.value}').join(', ')}',
              ),
            const SizedBox(height: 8),
            Text('Errores: ${s.errores} · Advertencias: ${s.advertencias}'),
          ],
        ),
      ),
    );
  }

  static String _capitalizar(String t) =>
      t.isEmpty ? t : '${t[0].toUpperCase()}${t.substring(1)}';
}
