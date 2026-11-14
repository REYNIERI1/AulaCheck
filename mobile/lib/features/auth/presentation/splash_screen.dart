import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/estados.dart';
import 'sesion_controller.dart';

/// Splash: verifica la sesión guardada. Ante un error de red o 5xx muestra
/// "Reintentar" sin borrar el token.
class SplashScreen extends ConsumerWidget {
  const SplashScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final estado = ref.watch(sesionControllerProvider);
    final tema = Theme.of(context);
    return Scaffold(
      key: const Key('splash'),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ContenidoCentrado(
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  ExcludeSemantics(
                    child: Icon(
                      Icons.fact_check_outlined,
                      size: 72,
                      color: tema.colorScheme.primary,
                    ),
                  ),
                  const SizedBox(height: 16),
                  Text(
                    Textos.appNombre,
                    style: tema.textTheme.headlineMedium,
                    textAlign: TextAlign.center,
                  ),
                  const SizedBox(height: 24),
                  if (estado is SesionErrorVerificacion)
                    EstadoError(
                      key: const Key('splash_error'),
                      mensaje: estado.error.mensaje,
                      onReintentar: () => ref
                          .read(sesionControllerProvider.notifier)
                          .reintentarVerificacion(),
                    )
                  else ...[
                    const EstadoCargando(),
                    Text(
                      Textos.verificandoSesion,
                      style: tema.textTheme.bodyMedium,
                      textAlign: TextAlign.center,
                    ),
                  ],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
