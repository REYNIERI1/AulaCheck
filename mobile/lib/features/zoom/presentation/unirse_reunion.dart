import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/config/textos_docente.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../data/zoom_repository.dart';
import 'providers_zoom.dart';

/// Abre una URL fuera de la app (Jitsi Meet o el navegador). Inyectable en pruebas.
final lanzadorUrlProvider = Provider<Future<bool> Function(Uri)>(
  (ref) =>
      (url) => launchUrl(url, mode: LaunchMode.externalApplication),
);

/// Pide a la API el enlace de ingreso (JWT firmado en el servidor) y lo abre.
/// El token no se muestra ni se guarda.
Future<void> abrirReunionJitsi(
  BuildContext context,
  WidgetRef ref,
  int sesionId,
) async {
  try {
    final enlace = await ref.read(zoomRepositoryProvider).enlaceJitsi(sesionId);
    final abierto = await ref.read(lanzadorUrlProvider)(Uri.parse(enlace.url));
    if (!abierto && context.mounted) avisar(context, TD.jitsiNoSeAbrio);
  } catch (e) {
    if (context.mounted) avisarError(context, e);
  }
}

/// Tarjeta del Estudiante: clases En curso con reunión real. Se actualiza sola
/// cada pocos segundos para que aparezca al iniciar el docente la clase.
class ClaseEnCursoEstudiante extends ConsumerStatefulWidget {
  const ClaseEnCursoEstudiante({super.key, this.periodo});

  /// Cada cuánto se consulta; `null` usa 10 s (las pruebas pasan `Duration.zero` para no usar temporizador).
  final Duration? periodo;

  @override
  ConsumerState<ClaseEnCursoEstudiante> createState() => _ClaseEnCursoState();
}

class _ClaseEnCursoState extends ConsumerState<ClaseEnCursoEstudiante> {
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    final p = widget.periodo ?? const Duration(seconds: 10);
    if (p > Duration.zero) {
      _timer = Timer.periodic(p, (_) {
        if (mounted) ref.invalidate(sesionesEnCursoProvider);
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
    final lista = ref.watch(sesionesEnCursoProvider).value;
    if (lista == null || lista.isEmpty) return const SizedBox.shrink();
    return Column(
      key: const Key('clases_en_curso'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const TituloBloque(TD.claseEnCurso),
        for (final s in lista)
          Card(
            key: Key('clase_en_curso_${s.sesionId}'),
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(
                    s.titulo,
                    style: Theme.of(context).textTheme.titleMedium,
                  ),
                  Text('${s.codigoAsignatura} · ${s.nombreAsignatura}'),
                  const SizedBox(height: 8),
                  BotonAccion(
                    key: Key('unirme_${s.sesionId}'),
                    texto: TD.unirmeReunion,
                    icono: Icons.videocam_rounded,
                    primario: true,
                    onPressed: () => abrirReunionJitsi(context, ref, s.sesionId),
                  ),
                ],
              ),
            ),
          ),
      ],
    );
  }
}
