import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../asistencia/presentation/acciones_asistencia.dart';
import '../../asistencia/presentation/providers_asistencia.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../../zoom/presentation/seccion_reunion.dart';
import '../data/sesiones_repository.dart';
import '../domain/modelos_sesiones.dart';
import 'formulario_sesion.dart';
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

class _DetalleSesionScreenState extends ConsumerState<DetalleSesionScreen> {
  bool _ocupado = false;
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

  List<Widget> _acciones(SesionClase s) {
    final prefijo = ref.read(prefijoRolProvider);
    void irAsistencia() => context.push('$prefijo/sesiones/${s.id}/asistencia');
    final libre = !_ocupado;
    switch (s.estado) {
      case EstadoSesionClase.programada:
        return [
          BotonAccion(
            key: const Key('accion_iniciar'),
            texto: TD.iniciar,
            icono: Icons.play_arrow,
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
          ),
          BotonAccion(
            key: const Key('accion_editar'),
            texto: TD.editar,
            icono: Icons.edit,
            onPressed: libre ? () => _editar(s) : null,
          ),
          BotonAccion(
            key: const Key('accion_cancelar'),
            texto: TD.cancelarSesion,
            icono: Icons.cancel_outlined,
            onPressed: libre ? () => _cancelar(s) : null,
          ),
        ];
      case EstadoSesionClase.enCurso:
        return [
          BotonAccion(
            key: const Key('accion_finalizar'),
            texto: TD.finalizar,
            icono: Icons.stop,
            primario: true,
            onPressed: libre
                ? () => _transicion(
                    s,
                    titulo: TD.finalizar,
                    pregunta: TD.confirmarFinalizar,
                    exito: TD.sesionFinalizada,
                    accion: (r) => r.finalizar(s.id),
                  )
                : null,
          ),
        ];
      case EstadoSesionClase.finalizada:
        return [
          BotonAccion(
            key: const Key('accion_vista_previa'),
            texto: TD.vistaPrevia,
            icono: Icons.preview,
            onPressed: irAsistencia,
          ),
          BotonAccion(
            key: const Key('accion_procesar'),
            texto: TD.procesar,
            icono: Icons.fact_check,
            primario: true,
            onPressed: libre
                ? () => _bloqueado(() => procesarAsistencia(context, ref, s))
                : null,
          ),
        ];
      case EstadoSesionClase.procesada:
        return [
          BotonAccion(
            key: const Key('accion_ver_asistencia'),
            texto: TD.verAsistencia,
            icono: Icons.fact_check,
            primario: true,
            onPressed: irAsistencia,
          ),
          BotonAccion(
            key: const Key('accion_recalcular'),
            texto: TD.recalcular,
            icono: Icons.refresh,
            onPressed: libre
                ? () => _bloqueado(() => recalcularAsistencia(context, ref, s))
                : null,
          ),
        ];
      case EstadoSesionClase.cancelada:
      case null:
        return const [
          Padding(
            padding: EdgeInsets.symmetric(vertical: 8),
            child: Text(TD.sinAcciones, key: Key('sin_acciones')),
          ),
        ];
    }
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
        title: Text(s0?.titulo ?? TD.sesion),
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
          const TituloSeccion(TD.acciones),
          ..._acciones(s),
          SeccionReunion(sesion: s),
          ExpansionTile(
            key: const Key('seccion_auditoria'),
            tilePadding: EdgeInsets.zero,
            title: const Text(TD.auditoria),
            children: [_Auditoria(s.id)],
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
      '${formatearFechaHora(inicio)}'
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
            Text(
              '${s.asignaturaCodigo} · ${s.asignaturaNombre}',
              style: Theme.of(context).textTheme.labelLarge,
            ),
            Text(s.titulo, style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: 8),
            ChipEstadoSesion(s.estadoApi, key: const Key('sesion_estado')),
            const SizedBox(height: 8),
            DatoEtiquetado(
              TD.programado,
              _rango(s.inicioProgramadoUtc, s.finProgramadoUtc),
            ),
            DatoEtiquetado(
              TD.real,
              s.inicioRealUtc == null
                  ? TD.sinIniciar
                  : _rango(s.inicioRealUtc!, s.finRealUtc),
            ),
            DatoEtiquetado(TD.tolerancia, '${s.toleranciaMinutos}'),
            DatoEtiquetado(
              TD.porcentajeMinimo,
              formatearNumero(s.porcentajeMinimo),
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
