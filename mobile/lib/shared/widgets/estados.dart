import 'package:flutter/material.dart';

import '../../core/config/textos.dart';
import 'componentes_hero.dart';

/// Indicador de carga.
class EstadoCargando extends StatelessWidget {
  const EstadoCargando({super.key = const Key('estado_cargando')});

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(32),
      child: Center(
        child: Semantics(
          label: Textos.cargando,
          child: const CircularProgressIndicator(),
        ),
      ),
    );
  }
}

/// Estado vacío con un mensaje útil (aspecto ilustrado: círculo verde suave con
/// ícono, título, ayuda y, si corresponde, un botón de acción).
class EstadoVacio extends StatelessWidget {
  const EstadoVacio({
    super.key = const Key('estado_vacio'),
    required this.mensaje,
    this.icono = Icons.inbox_rounded,
    this.titulo,
    this.ayuda,
    this.etiquetaAccion,
    this.iconoAccion = Icons.add_rounded,
    this.onAccion,
    this.claveAccion,
    this.compacto = false,
    this.decoracion,
  });

  final String mensaje;
  final IconData icono;
  final String? titulo;
  final String? ayuda;
  final String? etiquetaAccion;
  final IconData iconoAccion;
  final VoidCallback? onAccion;
  final Key? claveAccion;
  final bool compacto;
  final Widget? decoracion;

  @override
  Widget build(BuildContext context) {
    return EstadoVacioIlustrado(
      mensaje: mensaje,
      icono: icono,
      titulo: titulo,
      ayuda: ayuda,
      etiquetaAccion: etiquetaAccion,
      iconoAccion: iconoAccion,
      onAccion: onAccion,
      claveAccion: claveAccion,
      compacto: compacto,
      decoracion: decoracion,
    );
  }
}

/// Estado de error con mensaje en español y botón "Reintentar".
class EstadoError extends StatelessWidget {
  const EstadoError({
    super.key = const Key('estado_error'),
    required this.mensaje,
    required this.onReintentar,
  });

  final String mensaje;
  final VoidCallback onReintentar;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.all(32),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          ExcludeSemantics(
            child: Icon(
              Icons.error_outline,
              size: 48,
              color: tema.colorScheme.error,
            ),
          ),
          const SizedBox(height: 16),
          Text(
            mensaje,
            textAlign: TextAlign.center,
            style: tema.textTheme.bodyLarge,
          ),
          const SizedBox(height: 16),
          FilledButton.icon(
            key: const Key('boton_reintentar'),
            onPressed: onReintentar,
            icon: const Icon(Icons.refresh),
            label: const Text(Textos.reintentar),
          ),
        ],
      ),
    );
  }
}
