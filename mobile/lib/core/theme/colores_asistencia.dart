import 'package:flutter/material.dart';

/// Estados de asistencia del contrato. Helper reutilizable (fases 11 y 12):
/// el color siempre va acompañado de un ícono y una etiqueta.
enum EstadoAsistencia {
  presente('Presente', 'Presente', Icons.check_circle),
  tarde('Tarde', 'Tarde', Icons.schedule),
  ausente('Ausente', 'Ausente', Icons.cancel),
  justificado('Justificado', 'Justificado', Icons.verified);

  const EstadoAsistencia(this.valorApi, this.etiqueta, this.icono);
  final String valorApi;
  final String etiqueta;
  final IconData icono;

  static EstadoAsistencia? fromApi(Object? v) {
    for (final e in values) {
      if (e.valorApi == v) return e;
    }
    return null;
  }

  /// Colores con contraste AA sobre la superficie de cada tema.
  Color color(Brightness brillo) {
    final claro = brillo == Brightness.light;
    return switch (this) {
      presente => claro ? const Color(0xFF1B5E20) : const Color(0xFF81C784),
      tarde => claro ? const Color(0xFF7A4F00) : const Color(0xFFFFCA28),
      ausente => claro ? const Color(0xFFB71C1C) : const Color(0xFFEF9A9A),
      justificado => claro ? const Color(0xFF0D47A1) : const Color(0xFF90CAF9),
    };
  }

  Color colorEn(BuildContext context) => color(Theme.of(context).brightness);
}
