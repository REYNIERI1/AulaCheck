import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'marca_login.dart';

/// Indica que se acaba de iniciar sesión y debe mostrarse la bienvenida (una vez, ~1,3 s).
/// Solo se activa al iniciar sesión con correo y contraseña, no al restaurar una sesión guardada.
class BienvenidaPendiente extends Notifier<bool> {
  @override
  bool build() => false;

  void activar() => state = true;
  void terminar() => state = false;
}

final bienvenidaPendienteProvider =
    NotifierProvider<BienvenidaPendiente, bool>(BienvenidaPendiente.new);

/// Pantalla de bienvenida que se desvanece sola sobre el inicio. No bloquea los toques
/// (IgnorePointer) y no repite textos del inicio.
class BienvenidaSesion extends ConsumerStatefulWidget {
  const BienvenidaSesion({super.key});

  @override
  ConsumerState<BienvenidaSesion> createState() => _BienvenidaSesionState();
}

class _BienvenidaSesionState extends ConsumerState<BienvenidaSesion>
    with SingleTickerProviderStateMixin {
  late final AnimationController _c = AnimationController(
    vsync: this,
    duration: const Duration(milliseconds: 1300),
  );
  bool _corriendo = false;

  void _iniciar() {
    if (_corriendo) return;
    _corriendo = true;
    _c.forward(from: 0).whenComplete(() {
      if (mounted) ref.read(bienvenidaPendienteProvider.notifier).terminar();
      _corriendo = false;
    });
  }

  @override
  void dispose() {
    _c.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final activa = ref.watch(bienvenidaPendienteProvider);
    if (!activa) return const SizedBox.shrink();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _iniciar();
    });
    return IgnorePointer(
      child: AnimatedBuilder(
        animation: _c,
        builder: (context, _) {
          // Visible casi todo el tiempo y se desvanece en el último tramo.
          final t = _c.value;
          final opacidad = t < 0.6 ? 1.0 : (1 - (t - 0.6) / 0.4).clamp(0.0, 1.0);
          return Opacity(
            opacity: opacidad,
            child: Container(
              key: const Key('bienvenida'),
              decoration: const BoxDecoration(
                gradient: LinearGradient(
                  begin: Alignment.topCenter,
                  end: Alignment.bottomCenter,
                  colors: [PaletaLogin.verde, PaletaLogin.acento],
                ),
              ),
              child: Stack(
                fit: StackFit.expand,
                children: [
                  Align(
                    alignment: Alignment.bottomCenter,
                    child: ShaderMask(
                      // Funde el borde superior de la foto con el verde para que no se vea un corte.
                      shaderCallback: (r) => const LinearGradient(
                        begin: Alignment.topCenter,
                        end: Alignment.bottomCenter,
                        colors: [Colors.transparent, Colors.white],
                        stops: [0.0, 0.28],
                      ).createShader(r),
                      blendMode: BlendMode.dstIn,
                      child: Image.asset(
                        'assets/imagenes/bienvenida.png',
                        fit: BoxFit.fitWidth,
                        excludeFromSemantics: true,
                        errorBuilder: (_, _, _) => const SizedBox.shrink(),
                      ),
                    ),
                  ),
                  SafeArea(
                    child: Padding(
                      padding: const EdgeInsets.only(top: 56),
                      child: Align(
                        alignment: Alignment.topCenter,
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Container(
                              padding: const EdgeInsets.all(14),
                              decoration: BoxDecoration(
                                color: Colors.white.withValues(alpha: 0.16),
                                borderRadius: BorderRadius.circular(22),
                              ),
                              child: const Icon(
                                Icons.school_rounded,
                                size: 56,
                                color: Colors.white,
                              ),
                            ),
                            const SizedBox(height: 18),
                            const Text(
                              '¡Bienvenido a AulaCheck!',
                              textAlign: TextAlign.center,
                              style: TextStyle(
                                color: Colors.white,
                                fontSize: 28,
                                fontWeight: FontWeight.w800,
                              ),
                            ),
                            const SizedBox(height: 6),
                            const Text(
                              'UTH · CYBERFORCE',
                              style: TextStyle(color: Colors.white70, fontSize: 15),
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          );
        },
      ),
    );
  }
}
