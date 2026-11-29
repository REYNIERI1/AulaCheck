import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../shared/widgets/estados.dart';
import 'marca_login.dart';
import 'sesion_controller.dart';

/// Splash: verifica la sesión guardada. Ante un error de red o 5xx muestra
/// "Reintentar" sin borrar el token. Fondo ilustrado (imagen del proyecto) con las
/// marcas de UTH y CYBERFORCE; el indicador de carga gira de verdad.
class SplashScreen extends ConsumerWidget {
  const SplashScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final estado = ref.watch(sesionControllerProvider);
    final conError = estado is SesionErrorVerificacion;
    return Scaffold(
      key: const Key('splash'),
      backgroundColor: PaletaLogin.verde,
      body: Stack(
        fit: StackFit.expand,
        children: [
          Image.asset(
            'assets/imagenes/splash.png',
            key: const Key('splash_fondo'),
            fit: BoxFit.cover,
            alignment: Alignment.topCenter,
            excludeFromSemantics: true,
            errorBuilder: (_, _, _) => const ColoredBox(color: PaletaLogin.verde),
          ),
          SafeArea(
            child: LayoutBuilder(
              builder: (context, c) => SingleChildScrollView(
                child: ConstrainedBox(
                  constraints: BoxConstraints(minHeight: c.maxHeight),
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(24, 16, 24, 32),
                    child: Column(
                      children: [
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 18,
                            vertical: 10,
                          ),
                          decoration: BoxDecoration(
                            color: Colors.white.withValues(alpha: 0.94),
                            borderRadius: BorderRadius.circular(18),
                          ),
                          child: const CabeceraMarcas(),
                        ),
                        // El bloque de texto queda debajo del birrete de la ilustración.
                        SizedBox(
                          height: (c.maxHeight * 0.5 - 92).clamp(0.0, 4000.0),
                        ),
                        if (conError)
                          Card(
                            child: Padding(
                              padding: const EdgeInsets.all(12),
                              child: EstadoError(
                                key: const Key('splash_error'),
                                mensaje: estado.error.mensaje,
                                onReintentar: () => ref
                                    .read(sesionControllerProvider.notifier)
                                    .reintentarVerificacion(),
                              ),
                            ),
                          )
                        else
                          Column(
                            children: [
                              const Text(
                                '${Textos.appNombre} – UTH',
                                key: Key('splash_marca'),
                                textAlign: TextAlign.center,
                                style: TextStyle(
                                  color: Colors.white,
                                  fontSize: 32,
                                  fontWeight: FontWeight.w800,
                                  shadows: [
                                    Shadow(blurRadius: 12, color: Colors.black38),
                                  ],
                                ),
                              ),
                              const SizedBox(height: 4),
                              const Text(
                                'Sistema de asistencia académica',
                                textAlign: TextAlign.center,
                                style: TextStyle(
                                  color: Colors.white,
                                  fontSize: 15,
                                  shadows: [
                                    Shadow(blurRadius: 8, color: Colors.black38),
                                  ],
                                ),
                              ),
                              const SizedBox(height: 28),
                              const SizedBox(
                                width: 40,
                                height: 40,
                                child: CircularProgressIndicator(
                                  key: Key('estado_cargando'),
                                  color: Colors.white,
                                  strokeWidth: 3.5,
                                ),
                              ),
                              const SizedBox(height: 12),
                              const Text(
                                Textos.verificandoSesion,
                                style: TextStyle(color: Colors.white),
                                textAlign: TextAlign.center,
                              ),
                            ],
                          ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
