import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/time/reloj.dart';
import '../../../core/theme/app_theme.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/contenido.dart';
import '../../asistencia/presentation/acciones_asistencia.dart';
import '../../asistencia/presentation/providers_asistencia.dart';
import '../../zoom/presentation/seccion_reunion.dart';
import '../data/sesiones_repository.dart';
import '../domain/modelos_sesiones.dart';
import 'formulario_sesion.dart';
import 'pestanas_sesion.dart';
import 'providers_sesiones.dart';
import 'widgets_sesion.dart';

/// Detalle de sesión: Datos · Acciones · Reunión y simulador · Auditoría.
class DetalleSesionScreen extends ConsumerStatefulWidget {
  const DetalleSesionScreen({super.key, required this.sesionId});
  final int sesionId;

  @override
  ConsumerState<DetalleSesionScreen> createState() =>
      _DetalleSesionScreenState();
}

class _DetalleSesionScreenState extends ConsumerState<DetalleSesionScreen>
    with SingleTickerProviderStateMixin {
  bool _ocupado = false;
  late final TabController _tabs = TabController(length: 5, vsync: this)
    ..addListener(() {
      if (mounted) setState(() {});
    });

  @override
  void dispose() {
    _tabs.dispose();
    super.dispose();
  }

  int get _id => widget.sesionId;

  void _invalidar(SesionClase s) =>
      invalidarSesion(ref, sesionId: s.id, asignaturaId: s.asignaturaId);

  /// Transición con confirmación, sin doble envío. Con éxito o con error
  /// (p. ej. `TRANSICION_NO_PERMITIDA`) se refresca el estado real.
  Future<void> _transicion(
    SesionClase s, {
    required String titulo,
    required String pregunta,
    required String exito,
    required Future<Object?> Function(SesionesRepository repo) accion,
  }) async {
    if (_ocupado) return;
    final ok = await confirmar(
      context,
      titulo: titulo,
      mensaje: pregunta,
      textoConfirmar: titulo,
    );
    if (!ok || !mounted) return;
    await _ejecutar(s, exito, accion);
  }

  Future<void> _ejecutar(
    SesionClase s,
    String exito,
    Future<Object?> Function(SesionesRepository repo) accion,
  ) async {
    if (_ocupado) return;
    setState(() => _ocupado = true);
    Object? error;
    try {
      await accion(ref.read(sesionesRepositoryProvider));
    } catch (e) {
      error = e;
    }
    if (!mounted) return;
    _invalidar(s);
    setState(() => _ocupado = false);
    if (error == null) {
      avisar(context, exito);
    } else {
      await mostrarErrorDialogo(context, mapearError(error));
    }
  }

  Future<void> _cancelar(SesionClase s) async {
    if (_ocupado) return;
    quitarAvisos(context);
    final motivo = await showDialog<String>(
      context: context,
      builder: (_) => const _DialogoCancelar(),
    );
    if (motivo == null || !mounted) return;
    await _ejecutar(
      s,
      TD.sesionCancelada,
      (repo) => repo.cancelar(s.id, motivo: motivo),
    );
  }

  Future<void> _editar(SesionClase s) async {
    quitarAvisos(context);
    final guardada = await Navigator.of(context).push<Object?>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) =>
            FormularioSesion(asignaturaId: s.asignaturaId, sesion: s),
      ),
    );
    if (guardada != null && mounted) avisar(context, TD.sesionActualizada);
  }

  Future<void> _bloqueado(Future<void> Function() accion) async {
    if (_ocupado) return;
    setState(() => _ocupado = true);
    try {
      await accion();
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  /// Lleva a la pestaña "Participantes".
  Widget _botonParticipantes() => BotonAccion(
    key: const Key('accion_participantes'),
    tono: ColorAzulejo.marca,
    texto: TD.participaciones,
    icono: Icons.groups_rounded,
    onPressed: () => _tabs.animateTo(1),
  );

  /// Acción principal (botón ancho: verde, o rojo para Finalizar) y acciones
  /// secundarias (fila de azulejos de igual ancho).
  Widget _acciones(SesionClase s) {
    final prefijo = ref.read(prefijoRolProvider);
    void irAsistencia() => context.push('$prefijo/sesiones/${s.id}/asistencia');
    final libre = !_ocupado;
    Widget? principal;
    var secundarias = <Widget>[];
    switch (s.estado) {
      case EstadoSesionClase.programada:
        principal = BotonAccion(
          key: const Key('accion_iniciar'),
          texto: TD.iniciar,
          icono: Icons.play_arrow_rounded,
          primario: true,
          onPressed: libre
              ? () => _transicion(
                  s,
                  titulo: TD.iniciar,
                  pregunta: TD.confirmarIniciar,
                  exito: TD.sesionIniciada,
                  accion: (r) => r.iniciar(s.id),
                )
              : null,
        );
        secundarias = [
          BotonAccion(
            key: const Key('accion_editar'),
            tono: ColorAzulejo.marca,
            texto: TD.editar,
            icono: Icons.edit_rounded,
            onPressed: libre ? () => _editar(s) : null,
          ),
          BotonAccion(
            key: const Key('accion_cancelar'),
            tono: ColorAzulejo.rojo,
            texto: TD.cancelarSesion,
            icono: Icons.cancel_outlined,
            onPressed: libre ? () => _cancelar(s) : null,
          ),
        ];
      case EstadoSesionClase.enCurso:
        principal = BotonAccion(
          key: const Key('accion_finalizar'),
          texto: TD.finalizar,
          icono: Icons.stop_rounded,
          color: Paleta.rojo,
          onPressed: libre
              ? () => _transicion(
                  s,
                  titulo: TD.finalizar,
                  pregunta: TD.confirmarFinalizar,
                  exito: TD.sesionFinalizada,
                  accion: (r) => r.finalizar(s.id),
                )
              : null,
        );
        secundarias = [_botonParticipantes()];
      case EstadoSesionClase.finalizada:
        principal = BotonAccion(
          key: const Key('accion_procesar'),
          texto: TD.procesar,
          icono: Icons.fact_check_rounded,
          primario: true,
          onPressed: libre
              ? () => _bloqueado(() => procesarAsistencia(context, ref, s))
              : null,
        );
        secundarias = [
          BotonAccion(
            key: const Key('accion_vista_previa'),
            tono: ColorAzulejo.marca,
            texto: TD.vistaPrevia,
            icono: Icons.preview_rounded,
            onPressed: irAsistencia,
          ),
          _botonParticipantes(),
        ];
      case EstadoSesionClase.procesada:
        principal = BotonAccion(
          key: const Key('accion_ver_asistencia'),
          texto: TD.verAsistencia,
          icono: Icons.fact_check_rounded,
          primario: true,
          onPressed: irAsistencia,
        );
        secundarias = [
          BotonAccion(
            key: const Key('accion_recalcular'),
            tono: ColorAzulejo.marca,
            texto: TD.recalcular,
            icono: Icons.refresh_rounded,
            onPressed: libre
                ? () => _bloqueado(() => recalcularAsistencia(context, ref, s))
                : null,
          ),
          _botonParticipantes(),
        ];
      case EstadoSesionClase.cancelada:
      case null:
        return const Padding(
          padding: EdgeInsets.symmetric(vertical: 8),
          child: Text(TD.sinAcciones, key: Key('sin_acciones')),
        );
    }
    return Column(
      key: const Key('acciones_sesion'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        principal,
        FilaAcciones(hijos: secundarias),
      ],
    );
  }

  @override
  Widget build(BuildContext context) {
    final sesion = ref.watch(sesionProvider(_id));
    final prefijo = ref.watch(prefijoRolProvider);
    final s0 = sesion.value;
    return Scaffold(
      key: const Key('detalle_sesion'),
      appBar: AppBar(
        leading: BotonVolver(
          respaldo: s0 == null
              ? '$prefijo/asignaturas'
              : '$prefijo/asignaturas/${s0.asignaturaId}',
        ),
        title: const Text(TD.sesion),
      ),
      body: ListaAsync<SesionClase>(
        key: const Key('detalle_sesion_lista'),
        valor: sesion,
        onRefrescar: () {
          final s = ref.read(sesionProvider(_id)).value;
          if (s != null) _invalidar(s);
          return ref.refresh(sesionProvider(_id).future);
        },
        onReintentar: () => ref.invalidate(sesionProvider(_id)),
        esVacio: (_) => false,
        mensajeVacio: '',
        construir: (s) => [
          _Datos(s),
          _acciones(s),
          SeccionReunion(
            sesion: s,
            pie: (context, onVincular, puedeVincular) => PestanasSesion(
              sesion: s,
              controller: _tabs,
              onVincular: onVincular,
              puedeVincular: puedeVincular,
              auditoria: _Auditoria(s.id),
            ),
          ),
        ],
      ),
    );
  }
}

class _Datos extends StatelessWidget {
  const _Datos(this.s);
  final SesionClase s;

  String _rango(DateTime inicio, DateTime? fin) =>
      '${formatearFechaHoraCorta(inicio)}'
      '${fin == null ? '' : ' – ${formatearHora(fin)}'}';

  @override
  Widget build(BuildContext context) {
    return Card(
      key: const Key('sesion_datos'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const IconoAzulejo(Icons.videocam_rounded),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        '${s.asignaturaCodigo} · ${s.asignaturaNombre}',
                        style: Theme.of(context).textTheme.titleSmall,
                      ),
                      Text(
                        subtituloAsignatura(s),
                        style: Theme.of(context).textTheme.bodySmall,
                      ),
                    ],
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),
            Text(s.titulo, style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: 8),
            FilaEstadoSesion(
              s,
              estado: ChipEstadoSesion(
                s.estadoApi,
                key: const Key('sesion_estado'),
              ),
            ),
            const SizedBox(height: 8),
            DatoEtiquetado(
              TD.programado,
              _rango(s.inicioProgramadoUtc, s.finProgramadoUtc),
            ),
            DatoEtiquetado(
              TD.real,
              s.inicioRealUtc == null
                  ? TD.sinIniciar
                  : (s.finRealUtc == null
                        ? formatearHora(s.inicioRealUtc!)
                        : '${formatearHora(s.inicioRealUtc!)} – ${formatearHora(s.finRealUtc!)}'),
            ),
            Text(
              '${TD.tolerancia.split(' (').first} ${s.toleranciaMinutos} min · '
              'Mínimo ${formatearNumero(s.porcentajeMinimo)} %',
              key: const Key('sesion_tolerancia_minimo'),
            ),
            Text(
              s.parametrosPersonalizados
                  ? TD.parametrosPersonalizados
                  : TD.parametrosDeAsignatura,
              key: const Key('sesion_parametros_origen'),
            ),
          ],
        ),
      ),
    );
  }
}

class _Auditoria extends ConsumerWidget {
  const _Auditoria(this.sesionId);
  final int sesionId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return SeccionAsync<List<AuditoriaSesion>>(
      nombre: 'auditoria',
      valor: ref.watch(auditoriaSesionProvider(sesionId)),
      onReintentar: () => ref.invalidate(auditoriaSesionProvider(sesionId)),
      esVacio: (l) => l.isEmpty,
      mensajeVacio: TD.sinAuditoria,
      construir: (l) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          for (final a in l)
            Padding(
              key: Key('auditoria_${a.id}'),
              padding: const EdgeInsets.symmetric(vertical: 6),
              child: Text(
                '${a.accion} · ${a.usuarioNombre} · '
                '${formatearFechaHora(a.fechaUtc)}',
              ),
            ),
        ],
      ),
    );
  }
}

/// Cancelación con motivo opcional (≤ 500). Devuelve el motivo ('' si no hay)
/// o `null` si se descarta.
class _DialogoCancelar extends StatefulWidget {
  const _DialogoCancelar();

  @override
  State<_DialogoCancelar> createState() => _DialogoCancelarState();
}

class _DialogoCancelarState extends State<_DialogoCancelar> {
  final _motivo = TextEditingController();

  @override
  void dispose() {
    _motivo.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      key: const Key('dialogo_cancelar'),
      scrollable: true,
      title: const Text(TD.cancelarSesion),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Text(TD.confirmarCancelar),
          const SizedBox(height: 12),
          TextField(
            key: const Key('cancelar_motivo'),
            controller: _motivo,
            maxLength: 500,
            minLines: 1,
            maxLines: 3,
            decoration: const InputDecoration(labelText: TD.motivoOpcional),
          ),
        ],
      ),
      actions: [
        TextButton(
          key: const Key('cancelar_descartar'),
          onPressed: () => Navigator.of(context).pop(),
          child: const Text(TD.volver),
        ),
        FilledButton(
          key: const Key('cancelar_confirmar'),
          onPressed: () => Navigator.of(context).pop(_motivo.text.trim()),
          child: const Text(TD.cancelarSesion),
        ),
      ],
    );
  }
}
