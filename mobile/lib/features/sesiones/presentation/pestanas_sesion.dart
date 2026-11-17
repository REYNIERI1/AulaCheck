import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/config/textos_docente.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/contenido.dart';
import '../../asistencia/domain/modelos_asistencia.dart';
import '../../asistencia/presentation/acciones_asistencia.dart';
import '../../asistencia/presentation/providers_asistencia.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../../zoom/domain/modelos_zoom.dart';
import '../../zoom/presentation/seccion_reunion.dart';
import '../domain/modelos_sesiones.dart';
import 'providers_sesiones.dart';

/// Duración como `HH:MM:SS`.
String formatearDuracion(Duration d) {
  final s = d.isNegative ? 0 : d.inSeconds;
  String dos(int n) => n.toString().padLeft(2, '0');
  return '${dos(s ~/ 3600)}:${dos((s % 3600) ~/ 60)}:${dos(s % 60)}';
}

/// Cronómetro de la sesión: transcurrido en `EnCurso` (se actualiza cada
/// segundo con el reloj inyectable), duración real en `Finalizada`/`Procesada`
/// y la hora de inicio en `Programada`.
class CronometroSesion extends ConsumerStatefulWidget {
  const CronometroSesion(this.sesion, {super.key});
  final SesionClase sesion;

  @override
  ConsumerState<CronometroSesion> createState() => _CronometroSesionState();
}

class _CronometroSesionState extends ConsumerState<CronometroSesion> {
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    _armar();
  }

  @override
  void didUpdateWidget(CronometroSesion old) {
    super.didUpdateWidget(old);
    if (old.sesion.estadoApi != widget.sesion.estadoApi) _armar();
  }

  void _armar() {
    _timer?.cancel();
    _timer = null;
    if (widget.sesion.estado == EstadoSesionClase.enCurso) {
      _timer = Timer.periodic(const Duration(seconds: 1), (_) {
        if (mounted) setState(() {});
      });
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.sesion;
    final ahora = ref.read(relojProvider).ahoraUtc();
    final String texto;
    switch (s.estado) {
      case EstadoSesionClase.enCurso:
        texto = s.inicioRealUtc == null
            ? '00:00:00'
            : formatearDuracion(ahora.difference(s.inicioRealUtc!));
      case EstadoSesionClase.finalizada:
      case EstadoSesionClase.procesada:
        texto = (s.inicioRealUtc != null && s.finRealUtc != null)
            ? formatearDuracion(s.finRealUtc!.difference(s.inicioRealUtc!))
            : '—';
      case EstadoSesionClase.programada:
        final inicio = s.inicioProgramadoUtc.toLocal();
        final hoy = ahora.toLocal();
        final esHoy =
            inicio.year == hoy.year &&
            inicio.month == hoy.month &&
            inicio.day == hoy.day;
        texto = esHoy
            ? 'Inicia a las ${formatearHora(s.inicioProgramadoUtc)}'
            : formatearFechaHora(s.inicioProgramadoUtc);
      default:
        texto = '—';
    }
    final tema = Theme.of(context);
    return Semantics(
      label: 'Tiempo: $texto',
      excludeSemantics: true,
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(
            Icons.timer_outlined,
            size: 20,
            color: tema.colorScheme.onSurfaceVariant,
          ),
          const SizedBox(width: 4),
          Flexible(
            child: Text(
              texto,
              key: const Key('sesion_cronometro'),
              style: tema.textTheme.titleMedium?.copyWith(
                fontFeatures: const [FontFeature.tabularFigures()],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Pestañas de la sesión (las claves conservan las de las secciones desplegables
/// de la Fase 11): Asistencia · Participantes · No identificados · Línea de
/// tiempo · Auditoría. El contenido se carga al abrir cada pestaña.
class PestanasSesion extends ConsumerWidget {
  const PestanasSesion({
    super.key,
    required this.sesion,
    required this.controller,
    required this.onVincular,
    required this.puedeVincular,
    required this.auditoria,
  });

  final SesionClase sesion;
  final TabController controller;
  final void Function(ParticipanteNoIdentificado) onVincular;
  final bool puedeVincular;
  final Widget auditoria;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final tema = Theme.of(context);
    final cuerpo = switch (controller.index) {
      0 => _TabAsistencia(sesion),
      1 => CuerpoParticipaciones(sesion.id),
      2 => CuerpoNoIdentificados(
        sesionId: sesion.id,
        puedeVincular: puedeVincular,
        onVincular: onVincular,
      ),
      3 => CuerpoLineaTiempo(sesion.id),
      _ => auditoria,
    };
    return Column(
      key: const Key('pestanas_sesion'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const SizedBox(height: 8),
        Card(
          child: TabBar(
            controller: controller,
            isScrollable: true,
            tabAlignment: TabAlignment.start,
            labelColor: tema.colorScheme.primary,
            unselectedLabelColor: tema.colorScheme.onSurfaceVariant,
            indicatorColor: tema.colorScheme.primary,
            dividerColor: Colors.transparent,
            tabs: const [
              Tab(key: Key('tab_asistencia'), text: TD.asistencia),
              Tab(
                key: Key('seccion_participaciones'),
                text: TD.participaciones,
              ),
              Tab(
                key: Key('seccion_no_identificados'),
                text: TD.noIdentificados,
              ),
              Tab(key: Key('seccion_linea_tiempo'), text: TD.lineaTiempo),
              Tab(key: Key('seccion_auditoria'), text: TD.auditoria),
            ],
          ),
        ),
        const SizedBox(height: 8),
        cuerpo,
      ],
    );
  }
}

/// Pestaña "Asistencia": dona con el % al centro, leyenda, "Procesar
/// asistencia" (si aplica) y acceso a los ajustes manuales.
class _TabAsistencia extends ConsumerWidget {
  const _TabAsistencia(this.s);
  final SesionClase s;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final prefijo = ref.read(prefijoRolProvider);
    void irAsistencia() => context.push('$prefijo/sesiones/${s.id}/asistencia');
    final e = s.estado;
    if (e != EstadoSesionClase.finalizada && e != EstadoSesionClase.procesada) {
      return const Padding(
        padding: EdgeInsets.all(16),
        child: Text(
          TD.noDisponibleAsistencia,
          key: Key('tab_asistencia_no_disponible'),
        ),
      );
    }
    final procesada = e == EstadoSesionClase.procesada;
    final valor = procesada
        ? ref.watch(asistenciaProvider(s.id))
        : ref.watch(vistaPreviaProvider(s.id));
    return SeccionAsync<AsistenciaSesion>(
      nombre: 'tab_asistencia',
      valor: valor,
      onReintentar: () {
        ref.invalidate(asistenciaProvider(s.id));
        ref.invalidate(vistaPreviaProvider(s.id));
      },
      construir: (a) {
        final r = a.resumen;
        final asistidas = r.presentes + r.tardes;
        return Column(
          key: const Key('tab_asistencia_contenido'),
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  children: [
                    if (!procesada)
                      const Padding(
                        padding: EdgeInsets.only(bottom: 8),
                        child: Text(TD.vistaPreviaTitulo),
                      ),
                    DonaAsistencia(
                      key: const Key('asistencia_dona'),
                      centro: formatearPorcentaje(r.porcentajeAsistencia),
                      subtitulo: r.total == 0
                          ? null
                          : '$asistidas de ${r.total}',
                      segmentos: [
                        SegmentoDona(
                          r.presentes.toDouble(),
                          const Color(0xFF22A05A),
                        ),
                        SegmentoDona(
                          r.tardes.toDouble(),
                          const Color(0xFFF5A524),
                        ),
                        SegmentoDona(
                          r.ausentes.toDouble(),
                          const Color(0xFFD64545),
                        ),
                        SegmentoDona(
                          r.justificados.toDouble(),
                          const Color(0xFF2F80ED),
                        ),
                      ],
                      semantica:
                          '${TD.asistencia}: '
                          '${formatearPorcentaje(r.porcentajeAsistencia)}, '
                          '$asistidas de ${r.total}',
                    ),
                    const SizedBox(height: 12),
                    Wrap(
                      key: const Key('asistencia_leyenda'),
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
                ),
              ),
            ),
            if (!procesada)
              BotonAccion(
                key: const Key('asistencia_tab_procesar'),
                texto: TD.procesar,
                icono: Icons.fact_check_rounded,
                primario: true,
                onPressed: () async {
                  await procesarAsistencia(context, ref, s);
                },
              ),
            FilaLista(
              key: const Key('asistencia_ajustes'),
              titulo: procesada ? TD.ajusteManual : TD.vistaPrevia,
              subtitulo: procesada
                  ? 'Ver por estudiante e historial'
                  : 'Ver el detalle por estudiante',
              icono: Icons.edit_note_rounded,
              color: ColorAzulejo.ambar,
              onTap: irAsistencia,
            ),
          ],
        );
      },
    );
  }
}

/// Pastilla con el estado de la sesión y el cronómetro, en una fila adaptable.
class FilaEstadoSesion extends StatelessWidget {
  const FilaEstadoSesion(this.sesion, {super.key, required this.estado});
  final SesionClase sesion;
  final Widget estado;

  @override
  Widget build(BuildContext context) {
    return Wrap(
      spacing: 16,
      runSpacing: 8,
      crossAxisAlignment: WrapCrossAlignment.center,
      children: [estado, CronometroSesion(sesion)],
    );
  }
}

/// Texto de apoyo con el nombre de la asignatura y su sección.
String subtituloAsignatura(SesionClase s) {
  final partes = <String>[
    if (s.asignaturaSeccion.isNotEmpty) 'Sección ${s.asignaturaSeccion}',
    if (s.asignaturaPeriodo.isNotEmpty) s.asignaturaPeriodo,
  ];
  return partes.isEmpty ? Textos.appNombre : partes.join(' · ');
}
