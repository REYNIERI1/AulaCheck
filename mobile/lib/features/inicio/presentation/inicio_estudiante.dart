import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/router/rutas.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/componentes_hero.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../../shared/widgets/estados.dart';
import '../domain/modelos_inicio.dart';
import 'comunes_inicio.dart';
import 'perfil_estudiante.dart';
import '../../zoom/presentation/providers_zoom.dart';
import '../../zoom/presentation/unirse_reunion.dart';
import 'providers_inicio.dart';

/// Inicio del Estudiante: "Mis clases" y "Mi asistencia" por asignatura.
class InicioEstudiante extends ConsumerWidget {
  const InicioEstudiante({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final resumen = ref.watch(resumenAsistenciaProvider);
    return PaginaConCabecera(
      cuerpo: ListaAsync<List<ResumenAsistenciaAsignatura>>(
        key: const Key('inicio_estudiante'),
        valor: resumen,
        onRefrescar: () {
          ref.invalidate(matriculasEstudianteProvider);
          ref.invalidate(sesionesEnCursoProvider);
          return ref.refresh(resumenAsistenciaProvider.future);
        },
        onReintentar: () => ref.invalidate(resumenAsistenciaProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: Textos.sinAsistencia,
        encabezado: [
          const Align(
            alignment: Alignment.centerLeft,
            child: DistintivoSimulado(),
          ),
          const SizedBox(height: 8),
          const _HeroEstudiante(),
          const ClaseEnCursoEstudiante(),
          const _MisClases(),
          const TituloBloque(Textos.miAsistencia),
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

/// Tarjeta héroe: % de asistencia global (presentes + tardes sobre sesiones,
/// sumando las asignaturas). Sin sesiones procesadas muestra el estado vacío.
class _HeroEstudiante extends ConsumerWidget {
  const _HeroEstudiante();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = ref.watch(resumenAsistenciaProvider).value;
    if (l == null || l.isEmpty) return const SizedBox.shrink();
    final g = ResumenGlobal.de(l);
    if (g.sesiones == 0) {
      return Padding(
        padding: const EdgeInsets.only(bottom: 8),
        child: TarjetaHero(
          key: const Key('hero_estudiante'),
          etiqueta: Textos.miAsistencia,
          cifra: '—',
          subtitulo:
              '${Textos.sinSesionesProcesadas}. ${Textos.ayudaSinAsistencia}',
          icono: Icons.hourglass_empty_rounded,
        ),
      );
    }
    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: TarjetaHero(
        key: const Key('hero_estudiante'),
        etiqueta: 'Asistencia global',
        cifra: g.porcentajeTexto,
        subtitulo: '${g.asistidas} de ${g.sesiones} sesiones',
        icono: Icons.fact_check_rounded,
      ),
    );
  }
}

/// "Mis clases" (matrículas). Sin el nombre del profesor: la API no lo devuelve.
/// Si no hay datos (cargando, error o vacío) la sección no se muestra.
class _MisClases extends ConsumerWidget {
  const _MisClases();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = ref.watch(matriculasEstudianteProvider).value;
    if (l == null || l.isEmpty) return const SizedBox.shrink();
    return Column(
      key: const Key('mis_clases'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const TituloBloque(Textos.misClases),
        for (final m in l)
          FilaLista(
            key: Key('clase_${m.asignaturaId}'),
            titulo: m.nombre,
            subtitulo: '${m.codigo} · Sección ${m.seccion}',
            icono: Icons.menu_book_rounded,
            onTap: () =>
                context.push(Rutas.estudianteAsignatura(m.asignaturaId)),
          ),
      ],
    );
  }
}

/// Tarjeta de asistencia de una asignatura: % grande, barra de progreso,
/// "N de M" (presentes + tardes sobre sesiones) y conteos por estado.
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
    final asistidas = r.presentes + r.tardes;
    return Card(
      key: conClave ? Key('resumen_${r.asignaturaId}') : null,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  if (MediaQuery.textScalerOf(context).scale(1) <= 1.5) ...[
                    const IconoAzulejo(Icons.menu_book_rounded, tamano: 40),
                    const SizedBox(width: 12),
                  ],
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          r.codigo,
                          style: tema.textTheme.labelLarge?.copyWith(
                            color: tema.colorScheme.primary,
                          ),
                        ),
                        Text(r.nombre, style: tema.textTheme.titleSmall),
                        if (r.enRiesgo)
                          Padding(
                            padding: const EdgeInsets.only(top: 4),
                            child: Semantics(
                              label: Textos.enRiesgo,
                              excludeSemantics: true,
                              child: Chip(
                                key: Key('en_riesgo_${r.asignaturaId}'),
                                avatar: Icon(
                                  Icons.warning_amber_rounded,
                                  size: 18,
                                  color: tema.colorScheme.onErrorContainer,
                                ),
                                label: const Text(Textos.enRiesgo),
                                labelStyle: TextStyle(
                                  color: tema.colorScheme.onErrorContainer,
                                ),
                                backgroundColor:
                                    tema.colorScheme.errorContainer,
                                side: BorderSide.none,
                                visualDensity: VisualDensity.compact,
                              ),
                            ),
                          ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 12),
              if (r.sesiones == 0)
                // Sin sesiones procesadas: no se muestra un "0 %" engañoso ni conteos en 0.
                EstadoVacio(
                  key: Key('sin_sesiones_${r.asignaturaId}'),
                  compacto: true,
                  icono: Icons.hourglass_empty_rounded,
                  mensaje: Textos.sinSesionesProcesadas,
                  ayuda: Textos.ayudaSinAsistencia,
                )
              else ...[
                Semantics(
                  label:
                      '${Textos.asistencia}: $pct. '
                      '${Textos.asistidasDe(asistidas, r.sesiones)}',
                  excludeSemantics: true,
                  child: FittedBox(
                    fit: BoxFit.scaleDown,
                    alignment: Alignment.centerLeft,
                    child: Text(
                      pct,
                      style: tema.textTheme.headlineLarge?.copyWith(
                        fontWeight: FontWeight.w800,
                        color: ChipPorcentaje.colorDe(r.porcentajeAsistencia),
                      ),
                    ),
                  ),
                ),
                const SizedBox(height: 8),
                BarraProgreso(porcentaje: r.porcentajeAsistencia),
                const SizedBox(height: 8),
                Text(
                  '${Textos.sesiones}: ${r.sesiones} · '
                  '${Textos.asistidasDe(asistidas, r.sesiones)}',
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
