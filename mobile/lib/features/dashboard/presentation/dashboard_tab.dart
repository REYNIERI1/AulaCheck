import 'dart:math' as math;

import 'package:fl_chart/fl_chart.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/componentes_hero.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/estados.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../../shared/widgets/tarjeta_info.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../data/dashboard_repository.dart';
import '../domain/modelos_dashboard.dart';

/// Dashboard de la asignatura: tarjetas, barras por sesión, dona por estado y
/// lista de estudiantes en riesgo. Solo sesiones Procesadas.
class DashboardTab extends ConsumerWidget {
  const DashboardTab({
    super.key,
    required this.asignaturaId,
    this.alVerSesiones,
  });
  final int asignaturaId;

  /// Cambia a la pestaña Sesiones (botón del estado vacío).
  final VoidCallback? alVerSesiones;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return ListaAsync<ReporteAsignatura>(
      key: const Key('dashboard'),
      valor: ref.watch(reporteAsignaturaProvider(asignaturaId)),
      onRefrescar: () =>
          ref.refresh(reporteAsignaturaProvider(asignaturaId).future),
      onReintentar: () =>
          ref.invalidate(reporteAsignaturaProvider(asignaturaId)),
      esVacio: (r) => r.sinDatos,
      mensajeVacio: TD.sinProcesadas,
      vacio: () => EstadoVacio(
        mensaje: TD.sinProcesadas,
        titulo: TE.sinProcesadasTitulo,
        decoracion: const IlustracionEstadisticas(),
        etiquetaAccion: TE.verSesiones,
        iconoAccion: Icons.event_note_rounded,
        claveAccion: const Key('vacio_ver_sesiones'),
        onAccion: alVerSesiones,
      ),
      construir: (r) => [
        TarjetaInfo(
          key: const Key('dash_sesiones'),
          titulo: TD.sesionesProcesadas,
          valor: '${r.totalSesiones}',
          icono: Icons.fact_check_outlined,
        ),
        TarjetaInfo(
          key: const Key('dash_asistencia'),
          titulo: TD.asistenciaGeneral,
          valor: formatearPorcentaje(r.porcentajeAsistencia),
          icono: Icons.percent,
        ),
        TarjetaInfo(
          key: const Key('dash_riesgo'),
          titulo: TD.enRiesgo,
          valor: '${r.estudiantesEnRiesgo}',
          subtitulo: 'Umbral: ${formatearPorcentaje(r.umbralRiesgo)}',
          icono: Icons.warning_amber,
        ),
        const TituloSeccion(TD.asistenciaPorSesion),
        _Barras(r.sesiones),
        const TituloSeccion(TD.distribucion),
        _Dona(r),
        const TituloSeccion(TD.enRiesgo),
        if (r.enRiesgo.isEmpty)
          const IconoTexto(
            key: Key('dash_sin_riesgo'),
            icono: Icons.check_circle_outline,
            texto: TD.sinRiesgo,
          )
        else
          for (final e in r.enRiesgo)
            Card(
              key: Key('riesgo_${e.estudianteId}'),
              child: ListTile(
                leading: Icon(
                  Icons.warning_amber,
                  color: Theme.of(context).colorScheme.error,
                ),
                title: Text(e.nombreCompleto),
                subtitle: Text(
                  '${e.numeroCuenta} · '
                  '${formatearPorcentaje(e.porcentajeAsistencia)}',
                ),
              ),
            ),
      ],
    );
  }
}

class _Barras extends StatelessWidget {
  const _Barras(this.sesiones);
  final List<SesionReporte> sesiones;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final escala = MediaQuery.textScalerOf(context);
    final estilo = tema.textTheme.labelSmall;
    final altoTexto = escala.scale(estilo?.fontSize ?? 11);
    final anchoBarra = math.max(48.0, altoTexto * 3.4);
    final resumen = sesiones
        .map(
          (s) =>
              '${formatearFechaCorta(s.inicioRealUtc)}: '
              '${formatearPorcentaje(s.porcentajeAsistencia)}',
        )
        .join('; ');
    return Card(
      key: const Key('dash_barras'),
      child: Semantics(
        label: '${TD.asistenciaPorSesion}. $resumen',
        excludeSemantics: true,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(8, 16, 16, 8),
          child: LayoutBuilder(
            builder: (context, c) {
              final ancho = math.max(
                c.maxWidth,
                sesiones.length * anchoBarra + altoTexto * 3,
              );
              return SingleChildScrollView(
                scrollDirection: Axis.horizontal,
                child: SizedBox(
                  width: ancho,
                  height: 200 + altoTexto * 2,
                  child: BarChart(
                    BarChartData(
                      minY: 0,
                      maxY: 100,
                      barTouchData: const BarTouchData(enabled: false),
                      borderData: FlBorderData(show: false),
                      gridData: const FlGridData(
                        drawVerticalLine: false,
                        horizontalInterval: 25,
                      ),
                      titlesData: FlTitlesData(
                        topTitles: const AxisTitles(),
                        rightTitles: const AxisTitles(),
                        leftTitles: AxisTitles(
                          sideTitles: SideTitles(
                            showTitles: true,
                            interval: 25,
                            reservedSize: altoTexto * 2.4 + 8,
                            getTitlesWidget: (v, meta) => SideTitleWidget(
                              meta: meta,
                              child: Text('${v.toInt()}', style: estilo),
                            ),
                          ),
                        ),
                        bottomTitles: AxisTitles(
                          sideTitles: SideTitles(
                            showTitles: true,
                            reservedSize: altoTexto * 1.6 + 8,
                            getTitlesWidget: (v, meta) {
                              final i = v.toInt();
                              if (i < 0 || i >= sesiones.length) {
                                return const SizedBox.shrink();
                              }
                              return SideTitleWidget(
                                meta: meta,
                                child: Text(
                                  formatearFechaCorta(
                                    sesiones[i].inicioRealUtc,
                                  ),
                                  style: estilo,
                                ),
                              );
                            },
                          ),
                        ),
                      ),
                      barGroups: [
                        for (var i = 0; i < sesiones.length; i++)
                          BarChartGroupData(
                            x: i,
                            barRods: [
                              BarChartRodData(
                                toY: sesiones[i].porcentajeAsistencia
                                    .clamp(0, 100)
                                    .toDouble(),
                                width: 18,
                                color: tema.colorScheme.primary,
                                borderRadius: const BorderRadius.vertical(
                                  top: Radius.circular(4),
                                ),
                              ),
                            ],
                          ),
                      ],
                    ),
                  ),
                ),
              );
            },
          ),
        ),
      ),
    );
  }
}

class _Dona extends StatelessWidget {
  const _Dona(this.r);
  final ReporteAsignatura r;

  @override
  Widget build(BuildContext context) {
    final datos = <(EstadoAsistencia, int)>[
      (EstadoAsistencia.presente, r.presentes),
      (EstadoAsistencia.tarde, r.tardes),
      (EstadoAsistencia.ausente, r.ausentes),
      (EstadoAsistencia.justificado, r.justificados),
    ];
    final total = r.registros;
    String pct(int n) =>
        total == 0 ? '0 %' : formatearPorcentaje(n * 100 / total);
    final resumen = datos
        .map((d) => '${d.$1.etiqueta}: ${d.$2} (${pct(d.$2)})')
        .join('; ');
    return Card(
      key: const Key('dash_dona'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          children: [
            Semantics(
              label: '${TD.distribucion}. $resumen',
              excludeSemantics: true,
              child: SizedBox(
                height: 180,
                child: PieChart(
                  PieChartData(
                    centerSpaceRadius: 44,
                    sectionsSpace: 2,
                    pieTouchData: PieTouchData(enabled: false),
                    sections: [
                      for (final d in datos)
                        if (d.$2 > 0)
                          PieChartSectionData(
                            value: d.$2.toDouble(),
                            color: d.$1.colorEn(context),
                            radius: 32,
                            showTitle: false,
                          ),
                    ],
                  ),
                ),
              ),
            ),
            const SizedBox(height: 16),
            // Leyenda textual: nunca solo color.
            Align(
              alignment: Alignment.centerLeft,
              child: Wrap(
                key: const Key('dash_leyenda'),
                spacing: 16,
                runSpacing: 4,
                children: [
                  for (final d in datos)
                    Semantics(
                      label: '${d.$1.etiqueta}: ${d.$2} (${pct(d.$2)})',
                      excludeSemantics: true,
                      child: IconoTexto(
                        icono: d.$1.icono,
                        color: d.$1.colorEn(context),
                        texto: '${d.$1.etiqueta}: ${d.$2} (${pct(d.$2)})',
                        estilo: TextStyle(
                          color: d.$1.colorEn(context),
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
