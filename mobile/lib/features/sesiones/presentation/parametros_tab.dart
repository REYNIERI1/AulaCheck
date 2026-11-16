import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../data/sesiones_repository.dart';
import '../domain/modelos_sesiones.dart';
import 'campos_formulario.dart';
import 'providers_sesiones.dart';

/// Parámetros predeterminados de asistencia. El Administrador los edita; el
/// Docente solo los ve.
class ParametrosTab extends ConsumerWidget {
  const ParametrosTab({super.key, required this.asignaturaId});
  final int asignaturaId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final esAdmin = ref.watch(esAdministradorProvider);
    return ListaAsync<ParametrosAsistencia>(
      key: const Key('parametros'),
      valor: ref.watch(parametrosProvider(asignaturaId)),
      onRefrescar: () => ref.refresh(parametrosProvider(asignaturaId).future),
      onReintentar: () => ref.invalidate(parametrosProvider(asignaturaId)),
      esVacio: (_) => false,
      mensajeVacio: '',
      encabezado: const [
        TituloSeccion(TD.parametrosTitulo),
        Text(TD.parametrosNota),
        SizedBox(height: 8),
      ],
      construir: (p) => [
        if (esAdmin)
          _FormularioParametros(asignaturaId: asignaturaId, inicial: p)
        else ...[
          Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  DatoEtiquetado(
                    TD.tolerancia,
                    '${p.toleranciaMinutos}',
                    key: const Key('parametros_tolerancia_valor'),
                  ),
                  DatoEtiquetado(
                    TD.porcentajeMinimo,
                    formatearNumero(p.porcentajeMinimo),
                    key: const Key('parametros_porcentaje_valor'),
                  ),
                ],
              ),
            ),
          ),
          const IconoTexto(
            key: Key('parametros_solo_lectura'),
            icono: Icons.lock_outline,
            texto: TD.soloLectura,
          ),
        ],
      ],
    );
  }
}

class _FormularioParametros extends ConsumerStatefulWidget {
  const _FormularioParametros({
    required this.asignaturaId,
    required this.inicial,
  });
  final int asignaturaId;
  final ParametrosAsistencia inicial;

  @override
  ConsumerState<_FormularioParametros> createState() =>
      _FormularioParametrosState();
}

class _FormularioParametrosState extends ConsumerState<_FormularioParametros> {
  final _form = GlobalKey<FormState>();
  late final _tolerancia = TextEditingController(
    text: '${widget.inicial.toleranciaMinutos}',
  );
  late final _porcentaje = TextEditingController(
    text: formatearNumero(widget.inicial.porcentajeMinimo),
  );
  bool _enviando = false;
  String? _error;
  Map<String, List<String>> _campos = const {};

  @override
  void dispose() {
    _tolerancia.dispose();
    _porcentaje.dispose();
    super.dispose();
  }

  String? _servidor(String clave) {
    final l = _campos[clave];
    return (l == null || l.isEmpty) ? null : l.join('\n');
  }

  Future<void> _guardar() async {
    if (_enviando) return;
    setState(() {
      _error = null;
      _campos = const {};
    });
    if (!(_form.currentState?.validate() ?? false)) return;
    setState(() => _enviando = true);
    try {
      await ref
          .read(sesionesRepositoryProvider)
          .guardarParametros(
            widget.asignaturaId,
            ParametrosAsistencia(
              toleranciaMinutos: int.parse(_tolerancia.text.trim()),
              porcentajeMinimo: parsearDecimal(_porcentaje.text)!,
            ),
          );
      ref.invalidate(parametrosProvider(widget.asignaturaId));
      if (mounted) avisar(context, TD.parametrosGuardados);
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
    return Form(
      key: _form,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const SizedBox(height: 8),
          CampoEntero(
            key: const Key('parametros_tolerancia'),
            controller: _tolerancia,
            etiqueta: TD.tolerancia,
            enabled: !_enviando,
            validator: (v) =>
                validarEntero(v, min: 0, max: 60, mensaje: TD.vTolerancia) ??
                _servidor('toleranciaminutospredeterminada'),
          ),
          const SizedBox(height: 16),
          CampoEntero(
            key: const Key('parametros_porcentaje'),
            controller: _porcentaje,
            etiqueta: TD.porcentajeMinimo,
            decimal: true,
            enabled: !_enviando,
            validator: (v) =>
                validarPorcentaje(v, obligatorio: true) ??
                _servidor('porcentajeminimopredeterminado'),
          ),
          if (_error != null) ErrorFormulario(_error!),
          const SizedBox(height: 16),
          FilledButton(
            key: const Key('parametros_guardar'),
            onPressed: _enviando ? null : _guardar,
            child: const Text(TD.guardar),
          ),
        ],
      ),
    );
  }
}
