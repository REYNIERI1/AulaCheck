import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../data/sesiones_repository.dart';
import '../domain/modelos_sesiones.dart';
import 'campos_formulario.dart';
import 'providers_sesiones.dart';

/// Crear sesiones recurrentes. Devuelve (pop) cuántas se crearon.
class FormularioRecurrentes extends ConsumerStatefulWidget {
  const FormularioRecurrentes({super.key, required this.asignaturaId});
  final int asignaturaId;

  @override
  ConsumerState<FormularioRecurrentes> createState() =>
      _FormularioRecurrentesState();
}

class _FormularioRecurrentesState extends ConsumerState<FormularioRecurrentes> {
  final _form = GlobalKey<FormState>();
  final _titulo = TextEditingController();
  final _desde = TextEditingController();
  final _hasta = TextEditingController();
  final _hora = TextEditingController();
  final _duracion = TextEditingController(text: '60');
  final _tolerancia = TextEditingController();
  final _porcentaje = TextEditingController();
  final _dias = <DiaSemana>{};

  bool _enviando = false;
  String? _error;
  Map<String, List<String>> _campos = const {};

  @override
  void dispose() {
    for (final c in [
      _titulo,
      _desde,
      _hasta,
      _hora,
      _duracion,
      _tolerancia,
      _porcentaje,
    ]) {
      c.dispose();
    }
    super.dispose();
  }

  String? _servidor(String clave) {
    final l = _campos[clave];
    return (l == null || l.isEmpty) ? null : l.join('\n');
  }

  Future<void> _enviar() async {
    if (_enviando) return;
    setState(() {
      _error = null;
      _campos = const {};
    });
    if (!(_form.currentState?.validate() ?? false)) return;
    final desde = parsearFecha(_desde.text)!;
    final hasta = parsearFecha(_hasta.text)!;
    String? local;
    if (hasta.isBefore(desde)) {
      local = TD.vRangoFechas;
    } else if (hasta.difference(desde).inDays + 1 > 183) {
      local = TD.vRangoMaximo;
    } else if (_dias.isEmpty) {
      local = TD.vDias;
    }
    if (local != null) {
      setState(() => _error = local);
      return;
    }
    final datos = DatosRecurrencia(
      titulo: _titulo.text.trim(),
      fechaInicio: aFechaIso(desde),
      fechaFin: aFechaIso(hasta),
      dias: [
        for (final d in DiaSemana.values)
          if (_dias.contains(d)) d,
      ],
      horaInicio: textoHora(parsearHora(_hora.text)!),
      duracionMinutos: int.parse(_duracion.text.trim()),
      toleranciaMinutos: int.tryParse(_tolerancia.text.trim()),
      porcentajeMinimo: parsearDecimal(_porcentaje.text),
    );
    setState(() => _enviando = true);
    try {
      final total = await ref
          .read(sesionesRepositoryProvider)
          .crearRecurrentes(widget.asignaturaId, datos);
      ref.invalidate(listaSesionesProvider(widget.asignaturaId));
      if (mounted) Navigator.of(context).pop(total);
    } catch (e) {
      if (!mounted) return;
      final err = mapearError(e);
      if (!err.visible) return;
      setState(() {
        _error = err.mensaje;
        if (err is ErrorValidacion) {
          _campos = err.campos;
          // Errores que no corresponden a un campo visible (p. ej. 0 sesiones).
          final otros = err.campos.entries
              .where(
                (c) => !const {
                  'titulo',
                  'fechainicio',
                  'fechafin',
                  'horainicio',
                  'duracionminutos',
                  'toleranciaminutos',
                  'porcentajeminimo',
                }.contains(c.key),
              )
              .expand((c) => c.value);
          if (otros.isNotEmpty) _error = otros.join('\n');
        }
      });
      if (err is ErrorValidacion) _form.currentState?.validate();
    } finally {
      if (mounted) setState(() => _enviando = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Scaffold(
      key: const Key('formulario_recurrentes'),
      appBar: AppBar(title: const Text(TD.sesionesRecurrentes)),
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
                    key: const Key('rec_titulo'),
                    controller: _titulo,
                    enabled: !_enviando,
                    decoration: const InputDecoration(
                      labelText: TD.titulo,
                      errorMaxLines: 4,
                    ),
                    validator: (v) {
                      final t = (v ?? '').trim();
                      if (t.isEmpty) return TD.vTituloObligatorio;
                      if (t.length > 150) return TD.vTituloLargo;
                      return _servidor('titulo');
                    },
                  ),
                  const SizedBox(height: 16),
                  CampoFecha(
                    key: const Key('rec_fecha_inicio'),
                    controller: _desde,
                    etiqueta: TD.fechaInicial,
                    enabled: !_enviando,
                    errorServidor: _servidor('fechainicio'),
                  ),
                  const SizedBox(height: 16),
                  CampoFecha(
                    key: const Key('rec_fecha_fin'),
                    controller: _hasta,
                    etiqueta: TD.fechaFinal,
                    enabled: !_enviando,
                    errorServidor: _servidor('fechafin'),
                  ),
                  const SizedBox(height: 16),
                  Semantics(
                    header: true,
                    child: Text(
                      TD.diasSemana,
                      style: tema.textTheme.titleSmall,
                    ),
                  ),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    runSpacing: 4,
                    children: [
                      for (final d in DiaSemana.values)
                        FilterChip(
                          key: Key('rec_dia_${d.valorApi}'),
                          label: Text(d.etiqueta),
                          selected: _dias.contains(d),
                          onSelected: _enviando
                              ? null
                              : (s) => setState(
                                  () => s ? _dias.add(d) : _dias.remove(d),
                                ),
                        ),
                    ],
                  ),
                  const SizedBox(height: 16),
                  CampoHora(
                    key: const Key('rec_hora'),
                    controller: _hora,
                    etiqueta: TD.horaInicio,
                    enabled: !_enviando,
                    errorServidor: _servidor('horainicio'),
                  ),
                  const SizedBox(height: 8),
                  IconoTexto(
                    key: const Key('rec_nota_zona'),
                    icono: Icons.public,
                    texto: TD.notaZona,
                    color: tema.colorScheme.onSurfaceVariant,
                    estilo: tema.textTheme.bodyMedium?.copyWith(
                      color: tema.colorScheme.onSurfaceVariant,
                    ),
                  ),
                  const SizedBox(height: 16),
                  CampoEntero(
                    key: const Key('rec_duracion'),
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
                        _servidor('duracionminutos'),
                  ),
                  const SizedBox(height: 16),
                  CampoEntero(
                    key: const Key('rec_tolerancia'),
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
                        _servidor('toleranciaminutos'),
                  ),
                  const SizedBox(height: 16),
                  CampoEntero(
                    key: const Key('rec_porcentaje'),
                    controller: _porcentaje,
                    etiqueta: TD.porcentajeMinimo,
                    ayuda: TD.opcionalPredeterminado,
                    decimal: true,
                    enabled: !_enviando,
                    validator: (v) =>
                        validarPorcentaje(v) ?? _servidor('porcentajeminimo'),
                  ),
                  if (_error != null) ErrorFormulario(_error!),
                  const SizedBox(height: 16),
                  FilledButton(
                    key: const Key('rec_guardar'),
                    onPressed: _enviando ? null : _enviar,
                    child: _enviando
                        ? const SizedBox(
                            width: 24,
                            height: 24,
                            child: CircularProgressIndicator(strokeWidth: 3),
                          )
                        : const Text(TD.crearSesiones),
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
