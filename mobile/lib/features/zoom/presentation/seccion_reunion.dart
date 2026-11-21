import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../../sesiones/domain/modelos_sesiones.dart';
import '../../sesiones/presentation/providers_sesiones.dart';
import '../data/zoom_repository.dart';
import '../domain/modelos_zoom.dart';
import 'dialogos_zoom.dart';
import 'providers_zoom.dart';
import 'unirse_reunion.dart';

/// Reunión simulada, simulador de Zoom, participaciones, no identificados y
/// línea de tiempo de una sesión. Siempre con el distintivo "Datos simulados".
class SeccionReunion extends ConsumerStatefulWidget {
  const SeccionReunion({super.key, required this.sesion, this.pie});
  final SesionClase sesion;

  /// Contenido bajo el simulador (p. ej. pestañas). Recibe la acción de vincular
  /// y si se puede vincular. Sin él se muestran secciones desplegables.
  final Widget Function(
    BuildContext context,
    void Function(ParticipanteNoIdentificado) onVincular,
    bool puedeVincular,
  )?
  pie;

  @override
  ConsumerState<SeccionReunion> createState() => _SeccionReunionState();
}

class _SeccionReunionState extends ConsumerState<SeccionReunion> {
  bool _ocupado = false;
  Timer? _timer;

  int get _id => widget.sesion.id;

  @override
  void initState() {
    super.initState();
    // Reunión real en curso: las entradas y salidas llegan solas desde Jitsi
    // (webhooks); se refresca la lista cada pocos segundos.
    _timer = Timer.periodic(const Duration(seconds: 5), (_) {
      final r = ref.read(reunionProvider(_id)).value;
      if (!mounted ||
          r == null ||
          r.simulada ||
          widget.sesion.estado != EstadoSesionClase.enCurso) {
        return;
      }
      invalidarZoom(ref, _id);
    });
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _crearJitsi() async {
    final r = await _ejecutar(
      () => ref.read(zoomRepositoryProvider).crearReunionJitsi(_id),
    );
    if (r != null && mounted) avisar(context, TD.reunionRealCreada);
  }

  /// Ejecuta una acción sin doble envío; avisa del error y refresca.
  Future<T?> _ejecutar<T>(Future<T> Function() accion) async {
    if (_ocupado) return null;
    setState(() => _ocupado = true);
    try {
      return await accion();
    } catch (e) {
      if (mounted) {
        avisarError(context, e);
        // El estado de la sesión pudo cambiar (p. ej. ya no está activa).
        ref.invalidate(sesionProvider(_id));
      }
      return null;
    } finally {
      if (mounted) {
        invalidarZoom(ref, _id);
        setState(() => _ocupado = false);
      }
    }
  }

  Future<void> _crearReunion() async {
    final r = await _ejecutar(
      () => ref.read(zoomRepositoryProvider).crearReunion(_id),
    );
    if (r != null && mounted) avisar(context, TD.reunionCreada);
  }

  Future<void> _escenario() async {
    final nombre = await elegirEscenario(context);
    if (nombre == null || !mounted) return;
    final r = await _ejecutar(
      () => ref.read(zoomRepositoryProvider).ejecutarEscenario(_id, nombre),
    );
    if (r != null && mounted) await mostrarResultadoIngesta(context, r);
  }

  Future<void> _aleatorio() async {
    final p = await pedirParametrosAleatorio(context);
    if (p == null || !mounted) return;
    final r = await _ejecutar(
      () => ref.read(zoomRepositoryProvider).generarAleatorio(_id, p),
    );
    if (r != null && mounted) await mostrarResultadoIngesta(context, r);
  }

  Future<void> _vincular(ParticipanteNoIdentificado p) async {
    final estudianteId = await elegirEstudiante(
      context,
      widget.sesion.asignaturaId,
    );
    if (estudianteId == null || !mounted) return;
    final r = await _ejecutar(
      () => ref
          .read(zoomRepositoryProvider)
          .vincular(_id, p.idParticipanteExterno, estudianteId),
    );
    if (r != null && mounted) avisar(context, TD.participanteVinculado);
  }

  @override
  Widget build(BuildContext context) {
    final estado = widget.sesion.estado;
    final activa =
        estado == EstadoSesionClase.enCurso ||
        estado == EstadoSesionClase.finalizada;
    final puedeCrear =
        estado == EstadoSesionClase.programada ||
        estado == EstadoSesionClase.enCurso;
    final real = ref.watch(reunionProvider(_id)).value?.simulada == false;

    return Column(
      key: const Key('seccion_reunion'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        // Las pestañas (si se indican) van primero; el simulador queda debajo.
        if (widget.pie != null)
          widget.pie!(context, _vincular, activa && !_ocupado),
        TituloSeccion(real ? TD.reunionJitsi : TD.reunionSimulador),
        Align(
          alignment: Alignment.centerLeft,
          child: real ? const _DistintivoReal() : const DistintivoSimulado(),
        ),
        SeccionAsync<ReunionSimulada?>(
          nombre: 'reunion',
          valor: ref.watch(reunionProvider(_id)),
          onReintentar: () => ref.invalidate(reunionProvider(_id)),
          construir: (reunion) {
            if (reunion == null) {
              return Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  const Padding(
                    padding: EdgeInsets.symmetric(vertical: 8),
                    child: Text(TD.sinReunion, key: Key('reunion_sin')),
                  ),
                  if (puedeCrear) ...[
                    BotonAccion(
                      key: const Key('reunion_crear_jitsi'),
                      texto: TD.crearReunionJitsi,
                      icono: Icons.videocam_rounded,
                      primario: true,
                      onPressed: _ocupado ? null : _crearJitsi,
                    ),
                    BotonAccion(
                      key: const Key('reunion_crear'),
                      texto: TD.crearReunion,
                      icono: Icons.video_call_outlined,
                      onPressed: _ocupado ? null : _crearReunion,
                    ),
                  ] else
                    const Text(TD.reunionNoDisponible),
                ],
              );
            }
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Card(
                  key: const Key('reunion_datos'),
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        DatoEtiquetado(TD.proveedor, reunion.proveedor),
                        DatoEtiquetado(TD.idReunion, reunion.idReunionExterna),
                        DatoEtiquetado(
                          TD.eventosGuardados,
                          '${reunion.eventos}',
                        ),
                      ],
                    ),
                  ),
                ),
                if (!reunion.simulada) ...[
                  if (puedeCrear)
                    BotonAccion(
                      key: const Key('jitsi_unirme'),
                      texto: TD.unirmeModerador,
                      icono: Icons.videocam_rounded,
                      primario: true,
                      onPressed: _ocupado
                          ? null
                          : () => abrirReunionJitsi(context, ref, _id),
                    ),
                  const Padding(
                    padding: EdgeInsets.symmetric(vertical: 8),
                    child: Text(TD.jitsiAyudaDocente, key: Key('jitsi_ayuda')),
                  ),
                ] else if (activa) ...[
                  BotonAccion(
                    key: const Key('simulador_escenario'),
                    texto: TD.ejecutarEscenario,
                    icono: Icons.play_arrow,
                    primario: true,
                    onPressed: _ocupado ? null : _escenario,
                  ),
                  BotonAccion(
                    key: const Key('simulador_aleatorio'),
                    texto: TD.generarAleatorio,
                    icono: Icons.casino_outlined,
                    onPressed: _ocupado ? null : _aleatorio,
                  ),
                ] else
                  const Padding(
                    padding: EdgeInsets.symmetric(vertical: 8),
                    child: Text(
                      TD.simuladorSoloActiva,
                      key: Key('simulador_no_disponible'),
                    ),
                  ),
                if (_ocupado) const LinearProgressIndicator(),
              ],
            );
          },
        ),
        if (widget.pie == null) ...[
          ExpansionTile(
            key: const Key('seccion_participaciones'),
            tilePadding: EdgeInsets.zero,
            title: const Text(TD.participaciones),
            children: [CuerpoParticipaciones(_id)],
          ),
          ExpansionTile(
            key: const Key('seccion_no_identificados'),
            tilePadding: EdgeInsets.zero,
            title: const Text(TD.noIdentificados),
            children: [
              CuerpoNoIdentificados(
                sesionId: _id,
                puedeVincular: activa && !_ocupado,
                onVincular: _vincular,
              ),
            ],
          ),
          ExpansionTile(
            key: const Key('seccion_linea_tiempo'),
            tilePadding: EdgeInsets.zero,
            title: const Text(TD.lineaTiempo),
            children: [CuerpoLineaTiempo(_id)],
          ),
        ],
      ],
    );
  }
}

String _intervalo(IntervaloConexion i) =>
    '${formatearHora(i.entradaUtc)} – '
    '${i.salidaUtc == null ? TD.conectado : formatearHora(i.salidaUtc!)}';

class CuerpoParticipaciones extends ConsumerWidget {
  const CuerpoParticipaciones(this.sesionId, {super.key});
  final int sesionId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return SeccionAsync<List<ParticipacionEstudiante>>(
      nombre: 'participaciones',
      valor: ref.watch(participacionesProvider(sesionId)),
      onReintentar: () => ref.invalidate(participacionesProvider(sesionId)),
      esVacio: (l) => l.isEmpty,
      mensajeVacio: TD.sinParticipaciones,
      construir: (l) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          for (final p in l)
            Card(
              key: Key('participacion_${p.estudianteId}'),
              child: Padding(
                padding: const EdgeInsets.all(12),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      p.nombreCompleto,
                      style: Theme.of(context).textTheme.titleSmall,
                    ),
                    Text(p.numeroCuenta),
                    IconoTexto(
                      icono: Icons.timer_outlined,
                      texto:
                          '${formatearNumero(p.minutosConectadoBruto)} min · '
                          'Reconexiones: ${p.reconexiones}',
                    ),
                    IconoTexto(
                      icono: Icons.swap_horiz,
                      texto: p.intervalos.map(_intervalo).join(' · '),
                    ),
                  ],
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class CuerpoNoIdentificados extends ConsumerWidget {
  const CuerpoNoIdentificados({
    super.key,
    required this.sesionId,
    required this.puedeVincular,
    required this.onVincular,
  });

  final int sesionId;
  final bool puedeVincular;
  final void Function(ParticipanteNoIdentificado) onVincular;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return SeccionAsync<List<ParticipanteNoIdentificado>>(
      nombre: 'no_identificados',
      valor: ref.watch(noIdentificadosProvider(sesionId)),
      onReintentar: () => ref.invalidate(noIdentificadosProvider(sesionId)),
      esVacio: (l) => l.isEmpty,
      mensajeVacio: TD.sinNoIdentificados,
      construir: (l) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          for (final p in l)
            Card(
              key: Key('no_identificado_${p.idParticipanteExterno}'),
              child: Padding(
                padding: const EdgeInsets.all(12),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      p.nombreMostrado,
                      style: Theme.of(context).textTheme.titleSmall,
                    ),
                    if (p.email != null) Text(p.email!),
                    Text(
                      'Eventos: ${p.eventos}'
                      '${p.primerEventoUtc == null ? '' : ' · Desde ${formatearHora(p.primerEventoUtc!)}'}',
                    ),
                    Align(
                      alignment: Alignment.centerLeft,
                      child: TextButton.icon(
                        key: Key('vincular_${p.idParticipanteExterno}'),
                        onPressed: puedeVincular ? () => onVincular(p) : null,
                        icon: const Icon(Icons.link),
                        label: const Text(TD.vincular),
                      ),
                    ),
                  ],
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class CuerpoLineaTiempo extends ConsumerWidget {
  const CuerpoLineaTiempo(this.sesionId, {super.key});
  final int sesionId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final tema = Theme.of(context);
    return SeccionAsync<List<EventoLineaTiempo>>(
      nombre: 'linea_tiempo',
      valor: ref.watch(lineaTiempoProvider(sesionId)),
      onReintentar: () => ref.invalidate(lineaTiempoProvider(sesionId)),
      esVacio: (l) => l.isEmpty,
      mensajeVacio: TD.sinEventos,
      construir: (l) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          for (final e in l)
            Padding(
              key: Key('evento_${e.id}'),
              padding: const EdgeInsets.symmetric(vertical: 4),
              child: IconoTexto(
                icono: e.tipo == 'Ingreso' ? Icons.login : Icons.logout,
                color: e.resultado == 'Rechazado'
                    ? tema.colorScheme.error
                    : tema.colorScheme.primary,
                texto:
                    '${formatearHora(e.ocurridoEnUtc)} · ${e.tipo} · '
                    '${e.nombreMostrado}'
                    '${e.identificado ? '' : ' (no identificado)'} · '
                    '${e.resultado}'
                    '${e.anomalia == null ? '' : ' · ${e.anomalia}'}',
              ),
            ),
        ],
      ),
    );
  }
}

/// Distintivo de datos REALES (reunión de Jitsi); el de datos simulados no se muestra aquí.
class _DistintivoReal extends StatelessWidget {
  const _DistintivoReal();

  @override
  Widget build(BuildContext context) {
    return const Chip(
      key: Key('distintivo_real'),
      avatar: Icon(Icons.verified_outlined, size: 18),
      label: Text(TD.datosRealesJitsi),
    );
  }
}
