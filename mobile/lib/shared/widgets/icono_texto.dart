import 'package:flutter/material.dart';

/// Ícono + texto en una fila que nunca se desborda: el texto se ajusta en
/// varias líneas si no cabe (pantallas estrechas o escala de texto alta).
/// Seguro dentro de un `Wrap`.
class IconoTexto extends StatelessWidget {
  const IconoTexto({
    super.key,
    required this.icono,
    required this.texto,
    this.color,
    this.estilo,
    this.tamanoIcono = 18,
  });

  final IconData icono;
  final String texto;
  final Color? color;
  final TextStyle? estilo;
  final double tamanoIcono;

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icono, size: tamanoIcono, color: color),
        const SizedBox(width: 4),
        Flexible(child: Text(texto, style: estilo)),
      ],
    );
  }
}
