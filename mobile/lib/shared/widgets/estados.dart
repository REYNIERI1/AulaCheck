import 'package:flutter/material.dart';

import '../../core/config/textos.dart';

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

/// Estado vacío con un mensaje útil.
class EstadoVacio extends StatelessWidget {
  const EstadoVacio({
    super.key = const Key('estado_vacio'),
    required this.mensaje,
    this.icono = Icons.inbox_outlined,
  });

  final String mensaje;
  final IconData icono;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.all(32),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          ExcludeSemantics(
            child: Icon(icono, size: 48, color: tema.colorScheme.outline),
          ),
          const SizedBox(height: 16),
          Text(
            mensaje,
            textAlign: TextAlign.center,
            style: tema.textTheme.bodyLarge,
          ),
        ],
      ),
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
