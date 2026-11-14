import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

/// Reloj inyectable. La lógica trabaja siempre en UTC.
class Reloj {
  const Reloj();
  DateTime ahoraUtc() => DateTime.now().toUtc();
}

/// QA puede sustituirlo por un reloj fijo o desfasado.
final relojProvider = Provider<Reloj>((ref) => const Reloj());

/// Convierte un instante UTC a la hora local, solo para mostrarlo.
String formatearFechaHora(DateTime utc) {
  final local = utc.toLocal();
  try {
    return DateFormat('d MMM y, HH:mm', 'es').format(local);
  } catch (_) {
    // Datos de la localización aún no cargados (p. ej. en pruebas).
    return DateFormat('yyyy-MM-dd HH:mm').format(local);
  }
}

/// Número con hasta 2 decimales y coma decimal.
String formatearPorcentaje(num valor) {
  try {
    return '${NumberFormat('##0.##', 'es').format(valor)} %';
  } catch (_) {
    return '${valor.toStringAsFixed(2)} %';
  }
}
