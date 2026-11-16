import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/contenido.dart';
import '../../sesiones/presentation/campos_formulario.dart';
import '../data/asistencia_repository.dart';
import '../domain/modelos_asistencia.dart';
import 'providers_asistencia.dart';

/// Ajuste manual: estado + motivo obligatorio. Devuelve `true` si se guardó.
Future<bool> ajustarAsistencia(
  BuildContext context, {
  required int sesionId,
  required FilaAsistencia fila,
}) async {
  final ok = await showDialog<bool>(
    context: context,
    builder: (_) => _DialogoAjuste(sesionId: sesionId, fila: fila),
  );
  return ok == true;
}

class _DialogoAjuste extends ConsumerStatefulWidget {
  const _DialogoAjuste({required this.sesionId, required this.fila});
  final int sesionId;
  final FilaAsistencia fila;

  @override
  ConsumerState<_DialogoAjuste> createState() => _DialogoAjusteState();
}

class _DialogoAjusteState extends ConsumerState<_DialogoAjuste> {
  final _form = GlobalKey<FormState>();
  final _motivo = TextEditingController();
  EstadoAsistencia? _estado;
  bool _enviando = false;
  String? _error;
  Map<String, List<String>> _campos = const {};

  @override
  void dispose() {
    _motivo.dispose();
    super.dispose();
  }

  Future<void> _guardar() async {
    if (_enviando) return;
    setState(() {
      _error = null;
      _campos = const {};
    });
    final valido = _form.currentState?.validate() ?? false;
    if (_estado == null) {
      setState(() => _error = TD.vEstadoObligatorio);
      return;
    }
    if (!valido) return;
    setState(() => _enviando = true);
    try {
      await ref
          .read(asistenciaRepositoryProvider)
          .ajustar(
            widget.sesionId,
            widget.fila.estudianteId,
            estado: _estado!.valorApi,
            motivo: _motivo.text.trim(),
          );
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      if (!mounted) return;
      final err = mapearError(e);
      if (!err.visible) return;
      setState(() {
        _error = err.mensaje;
        if (err is ErrorValidacion) _campos = err.campos;
      });
      if (err is ErrorValidacion) _form.currentState?.validate();
    } finally {
      if (mounted) setState(() => _enviando = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      key: const Key('dialogo_ajuste'),
      scrollable: true,
      title: const Text(TD.ajustarAsistencia),
      content: Form(
        key: _form,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(widget.fila.nombreCompleto),
            const SizedBox(height: 12),
            Semantics(header: true, child: const Text(TD.nuevoEstado)),
            const SizedBox(height: 4),
            Wrap(
              spacing: 8,
              runSpacing: 4,
              children: [
                for (final e in EstadoAsistencia.values)
                  ChoiceChip(
                    key: Key('ajuste_estado_${e.valorApi}'),
                    avatar: Icon(e.icono, size: 18, color: e.colorEn(context)),
                    label: Text(e.etiqueta),
                    selected: _estado == e,
                    onSelected: _enviando
                        ? null
                        : (_) => setState(() => _estado = e),
                  ),
              ],
            ),
            const SizedBox(height: 12),
            TextFormField(
              key: const Key('ajuste_motivo'),
              controller: _motivo,
              enabled: !_enviando,
              maxLines: 3,
              minLines: 1,
              maxLength: 500,
              decoration: const InputDecoration(
                labelText: TD.motivo,
                errorMaxLines: 4,
              ),
              validator: (v) {
                final t = (v ?? '').trim();
                if (t.isEmpty || t.length > 500) return TD.vMotivoObligatorio;
                final l = _campos['motivo'];
                return (l == null || l.isEmpty) ? null : l.join('\n');
              },
            ),
            if (_error != null)
              ErrorFormulario(_error!, key: const Key('ajuste_error')),
          ],
        ),
      ),
      actions: [
        TextButton(
          key: const Key('ajuste_cancelar'),
          onPressed: _enviando ? null : () => Navigator.of(context).pop(false),
          child: const Text(TD.cancelar),
        ),
        FilledButton(
          key: const Key('ajuste_guardar'),
          onPressed: _enviando ? null : _guardar,
          child: const Text(TD.guardar),
        ),
      ],
    );
  }
}

/// Historial de ajustes manuales del estudiante en la sesión.
Future<void> mostrarHistorialAjustes(
  BuildContext context, {
  required int sesionId,
  required FilaAsistencia fila,
}) {
  final arg = (sesionId: sesionId, estudianteId: fila.estudianteId);
  return showDialog<void>(
    context: context,
    builder: (ctx) => Consumer(
      builder: (ctx, ref, _) => AlertDialog(
        key: const Key('dialogo_historial'),
        scrollable: true,
        title: const Text(TD.historialAjustes),
        content: SeccionAsync<List<AjusteAsistencia>>(
          nombre: 'ajustes',
          valor: ref.watch(ajustesProvider(arg)),
          onReintentar: () => ref.invalidate(ajustesProvider(arg)),
          esVacio: (l) => l.isEmpty,
          mensajeVacio: TD.sinAjustes,
          construir: (l) => Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              for (final a in l)
                Padding(
                  key: Key('ajuste_${a.id}'),
                  padding: const EdgeInsets.symmetric(vertical: 6),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        '${a.estadoAnterior} → ${a.estadoNuevo}',
                        style: const TextStyle(fontWeight: FontWeight.w600),
                      ),
                      Text(a.motivo),
                      Text(
                        '${a.usuarioNombre} · ${formatearFechaHora(a.fechaUtc)}',
                        style: Theme.of(ctx).textTheme.bodySmall,
                      ),
                    ],
                  ),
                ),
            ],
          ),
        ),
        actions: [
          FilledButton(
            key: const Key('historial_cerrar'),
            onPressed: () => Navigator.of(ctx).pop(),
            child: const Text(TD.cerrar),
          ),
        ],
      ),
    ),
  );
}
