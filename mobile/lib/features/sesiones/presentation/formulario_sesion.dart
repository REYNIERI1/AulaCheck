import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/contenido.dart';
import '../data/sesiones_repository.dart';
import '../domain/modelos_sesiones.dart';
import 'campos_formulario.dart';
import 'providers_sesiones.dart';

/// Crear o editar una sesión. Devuelve (pop) la sesión guardada.
class FormularioSesion extends ConsumerStatefulWidget {
  const FormularioSesion({super.key, required this.asignaturaId, this.sesion});

  final int asignaturaId;

  /// Si no es `null`, se edita esa sesión.
  final SesionClase? sesion;

  @override
  ConsumerState<FormularioSesion> createState() => _FormularioSesionState();
}

class _FormularioSesionState extends ConsumerState<FormularioSesion> {
  final _form = GlobalKey<FormState>();
  final _titulo = TextEditingController();
  final _fecha = TextEditingController();
  final _hora = TextEditingController();
  final _duracion = TextEditingController(text: '60');
  final _tolerancia = TextEditingController();
  final _porcentaje = TextEditingController();

  bool _enviando = false;
  String? _error;
  Map<String, List<String>> _campos = const {};

  @override
  void initState() {
    super.initState();
    final s = widget.sesion;
    if (s != null) {
      final inicio = s.inicioProgramadoUtc.toLocal();
      _titulo.text = s.titulo;
      _fecha.text = textoFecha(inicio);
      _hora.text = textoHora(TimeOfDay.fromDateTime(inicio));
      _duracion.text = '${s.duracionMinutos}';
      if (s.parametrosPersonalizados) {
        _tolerancia.text = '${s.toleranciaMinutos}';
        _porcentaje.text = formatearNumero(s.porcentajeMinimo);
      }
    }
  }

  @override
  void dispose() {
    for (final c in [
      _titulo,
      _fecha,
      _hora,
      _duracion,
      _tolerancia,
      _porcentaje,
    ]) {
      c.dispose();
    }
    super.dispose();
  }

  String? _servidor(List<String> claves) {
    for (final c in claves) {
      final l = _campos[c];
      if (l != null && l.isNotEmpty) return l.join('\n');
    }
    return null;
  }

  DateTime? _inicioLocal() {
    final f = parsearFecha(_fecha.text);
    final h = parsearHora(_hora.text);
    if (f == null || h == null) return null;
    return DateTime(f.year, f.month, f.day, h.hour, h.minute);
  }

  Future<void> _enviar() async {
    if (_enviando) return;
    setState(() {
      _error = null;
      _campos = const {};
    });
    if (!(_form.currentState?.validate() ?? false)) return;
    final inicio = _inicioLocal()!;
    if (!inicio.toUtc().isAfter(ref.read(relojProvider).ahoraUtc())) {
      setState(() => _error = TD.vInicioFuturo);
      return;
    }
    final datos = DatosSesion(
      titulo: _titulo.text.trim(),
      inicioUtc: inicio.toUtc(),
      finUtc: inicio
          .add(Duration(minutes: int.parse(_duracion.text.trim())))
          .toUtc(),
      toleranciaMinutos: int.tryParse(_tolerancia.text.trim()),
      porcentajeMinimo: parsearDecimal(_porcentaje.text),
    );
    setState(() => _enviando = true);
    try {
      final repo = ref.read(sesionesRepositoryProvider);
      final editada = widget.sesion;
      final guardada = editada == null
          ? await repo.crear(widget.asignaturaId, datos)
          : await repo.editar(editada.id, datos);
      ref.invalidate(listaSesionesProvider(widget.asignaturaId));
      if (editada != null) {
        ref.invalidate(sesionProvider(editada.id));
        ref.invalidate(auditoriaSesionProvider(editada.id));
      }
      if (mounted) Navigator.of(context).pop(guardada);
    } catch (e) {
      if (!mounted) return;
      final err = mapearError(e);
      if (!err.visible) return;
      setState(() {
        _error = err.mensaje;
        if (err is ErrorValidacion) _campos = err.campos;
      });
      if (err is ErrorValidacion) _form.currentState?.validate();
      if (err is ErrorReglaNegocio && widget.sesion != null) {
        // P. ej. SESION_NO_EDITABLE: el detalle debe reflejar el estado real.
        ref.invalidate(sesionProvider(widget.sesion!.id));
      }
    } finally {
      if (mounted) setState(() => _enviando = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final edicion = widget.sesion != null;
    return Scaffold(
      key: const Key('formulario_sesion'),
      appBar: AppBar(title: Text(edicion ? TD.editarSesion : TD.nuevaSesion)),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: ContenidoCentrado(
            child: Form(
              key: _form,
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  TextFormField(
                    key: const Key('sesion_titulo'),
                    controller: _titulo,
                    enabled: !_enviando,
                    textInputAction: TextInputAction.next,
                    decoration: const InputDecoration(
                      labelText: TD.titulo,
                      errorMaxLines: 4,
                    ),
                    validator: (v) {
                      final t = (v ?? '').trim();
                      if (t.isEmpty) return TD.vTituloObligatorio;
                      if (t.length > 150) return TD.vTituloLargo;
                      return _servidor(['titulo']);
                    },
                  ),
                  const SizedBox(height: 16),
                  CampoFecha(
                    key: const Key('sesion_fecha'),
                    controller: _fecha,
                    etiqueta: TD.fecha,
                    enabled: !_enviando,
                    errorServidor: _servidor(['inicioprogramadoutc']),
                  ),
                  const SizedBox(height: 16),
                  CampoHora(
                    key: const Key('sesion_hora'),
                    controller: _hora,
                    etiqueta: TD.horaInicio,
                    enabled: !_enviando,
                  ),
                  const SizedBox(height: 16),
                  CampoEntero(
                    key: const Key('sesion_duracion'),
                    controller: _duracion,
                    etiqueta: TD.duracion,
                    enabled: !_enviando,
                    validator: (v) =>
                        validarEntero(
                          v,
                          min: 15,
                          max: 480,
                          mensaje: TD.vDuracion,
                        ) ??
                        _servidor(['finprogramadoutc', 'duracionminutos']),
                  ),
                  const SizedBox(height: 16),
                  CampoEntero(
                    key: const Key('sesion_tolerancia'),
                    controller: _tolerancia,
                    etiqueta: TD.tolerancia,
                    ayuda: TD.opcionalPredeterminado,
                    enabled: !_enviando,
                    validator: (v) =>
                        validarEntero(
                          v,
                          min: 0,
                          max: 60,
                          mensaje: TD.vTolerancia,
                          obligatorio: false,
                        ) ??
                        _servidor(['toleranciaminutos']),
                  ),
                  const SizedBox(height: 16),
                  CampoEntero(
                    key: const Key('sesion_porcentaje'),
                    controller: _porcentaje,
                    etiqueta: TD.porcentajeMinimo,
                    ayuda: TD.opcionalPredeterminado,
                    decimal: true,
                    enabled: !_enviando,
                    validator: (v) =>
                        validarPorcentaje(v) ?? _servidor(['porcentajeminimo']),
                  ),
                  if (_error != null) ErrorFormulario(_error!),
                  const SizedBox(height: 16),
                  FilledButton(
                    key: const Key('sesion_guardar'),
                    onPressed: _enviando ? null : _enviar,
                    child: _enviando
                        ? const SizedBox(
                            width: 24,
                            height: 24,
                            child: CircularProgressIndicator(strokeWidth: 3),
                          )
                        : Text(edicion ? TD.guardar : TD.crear),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
