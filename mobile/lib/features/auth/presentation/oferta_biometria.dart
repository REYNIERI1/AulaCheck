import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../data/biometria.dart';
import 'bienvenida.dart';

/// Después de iniciar sesión con contraseña (y de la bienvenida), ofrece una sola vez activar el
/// ingreso con huella o rostro. No dibuja nada propio: solo abre el diálogo.
class OfertaBiometriaDialogo extends ConsumerStatefulWidget {
  const OfertaBiometriaDialogo({super.key});

  @override
  ConsumerState<OfertaBiometriaDialogo> createState() => _OfertaState();
}

class _OfertaState extends ConsumerState<OfertaBiometriaDialogo> {
  bool _mostrando = false;

  Future<void> _mostrar((String, String) datos) async {
    if (_mostrando) return;
    _mostrando = true;
    final oferta = ref.read(ofertaBiometriaProvider.notifier);
    final bio = ref.read(biometriaProvider);
    final cred = ref.read(credencialesBiometriaProvider);
    final activar = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        key: const Key('dialogo_biometria'),
        icon: const Icon(Icons.fingerprint_rounded, size: 40),
        title: const Text(Textos.biometriaOfertaTitulo),
        content: const Text(Textos.biometriaOfertaTexto),
        actions: [
          TextButton(
            key: const Key('biometria_no'),
            onPressed: () => Navigator.pop(context, false),
            child: const Text(Textos.biometriaAhoraNo),
          ),
          FilledButton(
            key: const Key('biometria_si'),
            onPressed: () => Navigator.pop(context, true),
            child: const Text(Textos.biometriaActivar),
          ),
        ],
      ),
    );
    oferta.descartar();
    if (activar == true && await bio.autenticar(Textos.biometriaMotivoActivar)) {
      await cred.guardar(datos.$1, datos.$2);
      if (mounted) {
        ScaffoldMessenger.of(context)
          ..hideCurrentSnackBar()
          ..showSnackBar(const SnackBar(content: Text(Textos.biometriaActivada)));
      }
    }
    _mostrando = false;
  }

  @override
  Widget build(BuildContext context) {
    final datos = ref.watch(ofertaBiometriaProvider);
    final bienvenida = ref.watch(bienvenidaPendienteProvider);
    if (datos != null && !bienvenida && !_mostrando) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _mostrar(datos);
      });
    }
    return const SizedBox.shrink();
  }
}
