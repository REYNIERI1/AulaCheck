import 'package:flutter/material.dart';

import '../../core/config/textos.dart';
import 'icono_texto.dart';

/// Distintivo discreto (estilo chip) que indica que los datos de Canvas y Zoom
/// son simulados. El texto se ajusta en varias líneas si no cabe.
class DistintivoSimulado extends StatelessWidget {
  const DistintivoSimulado({super.key = const Key('distintivo_simulado')});

  @override
  Widget build(BuildContext context) {
    final oscuro = Theme.of(context).brightness == Brightness.dark;
    final fondo = oscuro ? const Color(0xFF1F2F55) : const Color(0xFFE6EEFC);
    final texto = oscuro ? const Color(0xFFB7CCFF) : const Color(0xFF17428F);
    return Semantics(
      label: '${Textos.datosSimulados}. ${Textos.datosSimuladosDescripcion}',
      container: true,
      excludeSemantics: true,
      child: Tooltip(
        message: Textos.datosSimuladosDescripcion,
        child: Container(
          margin: const EdgeInsets.symmetric(vertical: 4),
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
          decoration: BoxDecoration(
            color: fondo,
            borderRadius: BorderRadius.circular(8),
          ),
          child: IconoTexto(
            icono: Icons.science_outlined,
            texto: Textos.datosSimulados,
            color: texto,
            estilo: Theme.of(context).textTheme.labelLarge
                ?.copyWith(color: texto),
          ),
        ),
      ),
    );
  }
}
