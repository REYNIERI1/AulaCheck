import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/router/rutas.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../domain/modelos_inicio.dart';
import 'comunes_inicio.dart';
import 'providers_inicio.dart';

/// "Mi asistencia" del Estudiante: una tarjeta por asignatura.
class InicioEstudiante extends ConsumerWidget {
  const InicioEstudiante({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final resumen = ref.watch(resumenAsistenciaProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(Textos.navInicio)),
      body: ListaAsync<List<ResumenAsistenciaAsignatura>>(
        key: const Key('inicio_estudiante'),
        valor: resumen,
        onRefrescar: () => ref.refresh(resumenAsistenciaProvider.future),
        onReintentar: () => ref.invalidate(resumenAsistenciaProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: Textos.sinAsistencia,
        encabezado: const [
          Bienvenida(),
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
          TituloSeccion(Textos.miAsistencia),
        ],
        construir: (l) => [
          for (final r in l)
            TarjetaResumenAsistencia(
              r,
              onTap: () =>
                  context.push(Rutas.estudianteAsignatura(r.asignaturaId)),
            ),
        ],
      ),
    );
  }
}

class TarjetaResumenAsistencia extends StatelessWidget {
  const TarjetaResumenAsistencia(
    this.r, {
    super.key,
    this.onTap,
    this.conClave = true,
  });
  final ResumenAsistenciaAsignatura r;

  /// Fase 12: abre el detalle de la asignatura.
  final VoidCallback? onTap;

  /// Si es `false`, la tarjeta no usa la `Key` `resumen_<id>` (encabezado del detalle).
  final bool conClave;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final pct = formatearPorcentaje(r.porcentajeAsistencia);
    return Card(
      key: conClave ? Key('resumen_${r.asignaturaId}') : null,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Wrap(
                spacing: 8,
                runSpacing: 4,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  Text(
                    r.codigo,
                    style: tema.textTheme.labelLarge?.copyWith(
                      color: tema.colorScheme.primary,
                    ),
                  ),
                  if (r.enRiesgo)
                    Semantics(
                      label: Textos.enRiesgo,
                      excludeSemantics: true,
                      child: Chip(
                        key: Key('en_riesgo_${r.asignaturaId}'),
                        avatar: Icon(
                          Icons.warning_amber,
                          size: 18,
                          color: tema.colorScheme.onErrorContainer,
                        ),
                        label: const Text(Textos.enRiesgo),
                        labelStyle: TextStyle(
                          color: tema.colorScheme.onErrorContainer,
                        ),
                        backgroundColor: tema.colorScheme.errorContainer,
                        side: BorderSide.none,
                        visualDensity: VisualDensity.compact,
                      ),
                    ),
                ],
              ),
              Text(r.nombre, style: tema.textTheme.titleMedium),
              const SizedBox(height: 8),
              if (r.sesiones == 0)
                // Sin sesiones procesadas: no se muestra un "0 %" engañoso ni conteos en 0.
                IconoTexto(
                  key: Key('sin_sesiones_${r.asignaturaId}'),
                  icono: Icons.hourglass_empty,
                  texto: Textos.sinSesionesProcesadas,
                  color: tema.colorScheme.onSurfaceVariant,
                  estilo: tema.textTheme.bodyLarge?.copyWith(
                    color: tema.colorScheme.onSurfaceVariant,
                  ),
                )
              else ...[
                Semantics(
                  label: '${Textos.asistencia}: $pct',
                  excludeSemantics: true,
                  child: Text(
                    '${Textos.asistencia}: $pct',
                    style: tema.textTheme.headlineSmall,
                  ),
                ),
                Text(
                  '${Textos.sesiones}: ${r.sesiones}',
                  style: tema.textTheme.bodyMedium,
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
              ],
            ],
          ),
        ),
      ),
    );
  }
}
