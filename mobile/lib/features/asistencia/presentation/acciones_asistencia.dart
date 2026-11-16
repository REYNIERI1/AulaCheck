import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/codigos_error.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../shared/widgets/acciones.dart';
import '../../sesiones/domain/modelos_sesiones.dart';
import '../../sesiones/presentation/providers_sesiones.dart';
import '../data/asistencia_repository.dart';
import '../domain/modelos_asistencia.dart';
import 'providers_asistencia.dart';

/// Procesa la asistencia de una sesión Finalizada. Maneja el margen pendiente,
/// la sesión corta (Docente: mensaje; Administrador: confirmación y reenvío) y
/// los conflictos de estado. Devuelve `true` si quedó Procesada.
Future<bool> procesarAsistencia(
  BuildContext context,
  WidgetRef ref,
  SesionClase sesion,
) async {
  final ok = await confirmar(
    context,
    titulo: TD.procesar,
    mensaje: TD.confirmarProcesar,
    textoConfirmar: TD.procesar,
  );
  if (!ok || !context.mounted) return false;
  final repo = ref.read(asistenciaRepositoryProvider);
  final esAdmin = ref.read(esAdministradorProvider);

  Future<bool> intentar({required bool confirmarCorta}) async {
    try {
      await repo.procesar(sesion.id, confirmarSesionCorta: confirmarCorta);
      return true;
    } catch (e) {
      final err = mapearError(e);
      if (!context.mounted) return false;
      if (err is ErrorReglaNegocio &&
          err.codigo == CodigosError.sesionCortaConfirmacion &&
          esAdmin &&
          !confirmarCorta) {
        final seguir = await confirmar(
          context,
          titulo: TD.sesionCortaTitulo,
          mensaje: TD.sesionCortaConfirmar,
          textoConfirmar: TD.procesarIgual,
        );
        if (!seguir || !context.mounted) return false;
        return intentar(confirmarCorta: true);
      }
      await mostrarErrorDialogo(context, err);
      return false;
    }
  }

  final procesada = await intentar(confirmarCorta: false);
  if (!context.mounted) return procesada;
  // Con éxito o con error (p. ej. TRANSICION_NO_PERMITIDA) se refresca el estado.
  invalidarSesion(ref, sesionId: sesion.id, asignaturaId: sesion.asignaturaId);
  if (procesada) avisar(context, TD.asistenciaProcesada);
  return procesada;
}

/// Recalcula una sesión Procesada y muestra el resumen de cambios.
Future<void> recalcularAsistencia(
  BuildContext context,
  WidgetRef ref,
  SesionClase sesion,
) async {
  final ok = await confirmar(
    context,
    titulo: TD.recalcular,
    mensaje: TD.confirmarRecalcular,
    textoConfirmar: TD.recalcular,
  );
  if (!ok || !context.mounted) return;
  final repo = ref.read(asistenciaRepositoryProvider);
  ResultadoRecalculo? r;
  ErrorApp? error;
  var nombres = <int, String>{};
  try {
    r = await repo.recalcular(sesion.id);
    if (r.cambiosDeEstado.isNotEmpty) {
      try {
        final a = await repo.asistencia(sesion.id);
        nombres = {for (final f in a.filas) f.estudianteId: f.nombreCompleto};
      } catch (_) {
        // Sin nombres: se muestran los Id.
      }
    }
  } catch (e) {
    error = mapearError(e);
  }
  if (!context.mounted) return;
  invalidarSesion(ref, sesionId: sesion.id, asignaturaId: sesion.asignaturaId);
  if (error != null) {
    await mostrarErrorDialogo(context, error);
    return;
  }
  final res = r!;
  await showDialog<void>(
    context: context,
    builder: (ctx) => AlertDialog(
      key: const Key('resultado_recalculo'),
      scrollable: true,
      title: const Text(TD.resultadoRecalculo),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          DatoEtiquetado('Nuevas', '${res.nuevas}'),
          DatoEtiquetado('Actualizadas', '${res.actualizadas}'),
          DatoEtiquetado('Sin cambios', '${res.sinCambios}'),
          DatoEtiquetado('Manuales conservadas', '${res.manualesConservadas}'),
          const SizedBox(height: 8),
          if (res.cambiosDeEstado.isEmpty)
            const Text(TD.sinCambiosEstado)
          else
            for (final c in res.cambiosDeEstado)
              Text(
                '${nombres[c.estudianteId] ?? 'Estudiante ${c.estudianteId}'}: '
                '${c.anterior} → ${c.nuevo}',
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
