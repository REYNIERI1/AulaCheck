import 'package:flutter/material.dart';

/// Tarjeta con ícono, título, valor y subtítulo opcionales.
class TarjetaInfo extends StatelessWidget {
  const TarjetaInfo({
    super.key,
    required this.titulo,
    required this.icono,
    this.valor,
    this.subtitulo,
    this.onTap,
    this.semantica,
  });

  final String titulo;
  final IconData icono;
  final String? valor;
  final String? subtitulo;
  final VoidCallback? onTap;

  /// Etiqueta de accesibilidad; por defecto se compone con los textos.
  final String? semantica;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final etiqueta = semantica ?? [titulo, ?valor, ?subtitulo].join('. ');
    return Card(
      child: Semantics(
        button: onTap != null,
        label: etiqueta,
        excludeSemantics: true,
        child: InkWell(
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 48),
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Row(
                children: [
                  Icon(icono, color: tema.colorScheme.primary, size: 32),
                  const SizedBox(width: 16),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(titulo, style: tema.textTheme.titleMedium),
                        if (valor != null)
                          Text(
                            valor!,
                            style: tema.textTheme.headlineSmall?.copyWith(
                              color: tema.colorScheme.primary,
                            ),
                          ),
                        if (subtitulo != null)
                          Text(
                            subtitulo!,
                            style: tema.textTheme.bodyMedium?.copyWith(
                              color: tema.colorScheme.onSurfaceVariant,
                            ),
                          ),
                      ],
                    ),
                  ),
                  if (onTap != null) const Icon(Icons.chevron_right),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
