import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../sesiones/domain/modelos_sesiones.dart';
import '../../sesiones/presentation/campos_formulario.dart';
import '../../sesiones/presentation/providers_sesiones.dart';
import '../domain/modelos_zoom.dart';
import 'providers_zoom.dart';

/// Lista de escenarios del simulador. Devuelve el nombre elegido.
Future<String?> elegirEscenario(BuildContext context) => showDialog<String>(
  context: context,
  builder: (ctx) => Consumer(
    builder: (ctx, ref, _) => AlertDialog(
      key: const Key('dialogo_escenarios'),
      scrollable: true,
      title: const Text(TD.escenarios),
      contentPadding: const EdgeInsets.symmetric(vertical: 8),
      content: SeccionAsync<List<EscenarioZoom>>(
        nombre: 'escenarios',
        valor: ref.watch(escenariosProvider),
        onReintentar: () => ref.invalidate(escenariosProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: TD.sinEscenarios,
        construir: (l) => Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            for (final e in l)
              ListTile(
                key: Key('escenario_${e.nombre}'),
                title: Text(e.nombre),
                subtitle: Text(e.descripcion),
                onTap: () => Navigator.of(ctx).pop(e.nombre),
              ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(ctx).pop(),
          child: const Text(TD.cancelar),
        ),
      ],
    ),
  ),
);

/// Selector de estudiante con matrícula Activa. Devuelve su Id.
Future<int?> elegirEstudiante(BuildContext context, int asignaturaId) =>
    showDialog<int>(
      context: context,
      builder: (ctx) => Consumer(
        builder: (ctx, ref, _) => AlertDialog(
          key: const Key('dialogo_vincular'),
          scrollable: true,
          title: const Text(TD.vincularCon),
          contentPadding: const EdgeInsets.symmetric(vertical: 8),
          content: SeccionAsync<List<MatriculaAsignatura>>(
            nombre: 'matriculados',
            valor: ref.watch(matriculasActivasProvider(asignaturaId)),
            onReintentar: () =>
                ref.invalidate(matriculasActivasProvider(asignaturaId)),
            esVacio: (l) => l.isEmpty,
            mensajeVacio: TD.sinMatriculados,
            construir: (l) => Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                for (final m in l)
                  ListTile(
                    key: Key('vincular_estudiante_${m.estudianteId}'),
                    title: Text(m.nombreCompleto),
                    subtitle: Text(m.numeroCuenta),
                    onTap: () => Navigator.of(ctx).pop(m.estudianteId),
                  ),
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(),
              child: const Text(TD.cancelar),
            ),
          ],
        ),
      ),
    );

/// Resultado de una simulación (escenario o aleatorio).
Future<void> mostrarResultadoIngesta(BuildContext context, ResultadoIngesta r) {
  final codigos = <String, int>{};
  for (final a in r.anomalias) {
    codigos[a.codigo] = (codigos[a.codigo] ?? 0) + 1;
  }
  return showDialog<void>(
    context: context,
    builder: (ctx) => AlertDialog(
      key: const Key('resultado_ingesta'),
      scrollable: true,
      title: const Text(TD.resultadoIngesta),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          DatoEtiquetado('Recibidos', '${r.recibidos}'),
          DatoEtiquetado('Nuevos', '${r.nuevos}'),
          DatoEtiquetado('Duplicados', '${r.duplicados}'),
          DatoEtiquetado('Aceptados', '${r.aceptados}'),
          DatoEtiquetado('Rechazados', '${r.rechazados}'),
          DatoEtiquetado(
            'Anomalías',
            codigos.isEmpty
                ? '0'
                : '${r.anomalias.length} '
                      '(${codigos.entries.map((e) => '${e.key}: ${e.value}').join(', ')})',
          ),
          DatoEtiquetado(
            TD.participaciones,
            'creadas ${r.participacionesCreadas}, '
            'actualizadas ${r.participacionesActualizadas}, '
            'eliminadas ${r.participacionesEliminadas}, '
            'sin cambios ${r.participacionesSinCambios}',
          ),
          DatoEtiquetado(TD.noIdentificados, '${r.noIdentificados}'),
          if (r.participantesOmitidos > 0)
            DatoEtiquetado(
              'Participantes omitidos',
              '${r.participantesOmitidos}',
            ),
        ],
      ),
      actions: [
        FilledButton(
          key: const Key('resultado_cerrar'),
          onPressed: () => Navigator.of(ctx).pop(),
          child: const Text(TD.cerrar),
        ),
      ],
    ),
  );
}

/// Formulario del generador aleatorio. Devuelve los parámetros validados.
Future<ParametrosAleatorio?> pedirParametrosAleatorio(BuildContext context) =>
    showDialog<ParametrosAleatorio>(
      context: context,
      builder: (_) => const _DialogoAleatorio(),
    );

class _DialogoAleatorio extends StatefulWidget {
  const _DialogoAleatorio();

  @override
  State<_DialogoAleatorio> createState() => _DialogoAleatorioState();
}

class _DialogoAleatorioState extends State<_DialogoAleatorio> {
  final _form = GlobalKey<FormState>();
  final _semilla = TextEditingController(text: '1');
  final _participantes = TextEditingController(text: '10');
  final _noIdentificados = TextEditingController(text: '10');
  final _reconexiones = TextEditingController(text: '2');

  @override
  void dispose() {
    for (final c in [
      _semilla,
      _participantes,
      _noIdentificados,
      _reconexiones,
    ]) {
      c.dispose();
    }
    super.dispose();
  }

  void _aceptar() {
    if (!(_form.currentState?.validate() ?? false)) return;
    Navigator.of(context).pop(
      ParametrosAleatorio(
        semilla: int.parse(_semilla.text.trim()),
        participantes: int.parse(_participantes.text.trim()),
        porcentajeNoIdentificados: int.parse(_noIdentificados.text.trim()),
        reconexionesMaximas: int.parse(_reconexiones.text.trim()),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      key: const Key('dialogo_aleatorio'),
      scrollable: true,
      title: const Text(TD.generarAleatorio),
      content: Form(
        key: _form,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            CampoEntero(
              key: const Key('aleatorio_semilla'),
              controller: _semilla,
              etiqueta: TD.semilla,
              validator: (v) =>
                  int.tryParse((v ?? '').trim()) == null ? TD.vEntero : null,
            ),
            const SizedBox(height: 12),
            CampoEntero(
              key: const Key('aleatorio_participantes'),
              controller: _participantes,
              etiqueta: TD.participantes,
              validator: (v) =>
                  validarEntero(v, min: 1, max: 60, mensaje: TD.vParticipantes),
            ),
            const SizedBox(height: 12),
            CampoEntero(
              key: const Key('aleatorio_no_identificados'),
              controller: _noIdentificados,
              etiqueta: TD.noIdentificadosPct,
              validator: (v) => validarEntero(
                v,
                min: 0,
                max: 50,
                mensaje: TD.vNoIdentificados,
              ),
            ),
            const SizedBox(height: 12),
            CampoEntero(
              key: const Key('aleatorio_reconexiones'),
              controller: _reconexiones,
              etiqueta: TD.reconexionesMax,
              validator: (v) =>
                  validarEntero(v, min: 0, max: 5, mensaje: TD.vReconexiones),
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text(TD.cancelar),
        ),
        FilledButton(
          key: const Key('aleatorio_generar'),
          onPressed: _aceptar,
          child: const Text(TD.generar),
        ),
      ],
    );
  }
}
