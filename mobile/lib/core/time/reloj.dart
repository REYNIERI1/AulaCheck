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

String _formato(String patron, String respaldo, DateTime local) {
  try {
    return DateFormat(patron, 'es').format(local);
  } catch (_) {
    return DateFormat(respaldo).format(local);
  }
}

/// Fecha local (sin hora).
String formatearFecha(DateTime utc) =>
    _formato('EEE d MMM y', 'yyyy-MM-dd', utc.toLocal());

/// Hora local `HH:mm`.
String formatearHora(DateTime utc) => DateFormat('HH:mm').format(utc.toLocal());

/// Fecha corta local para ejes de gráficos (`d/M`).
String formatearFechaCorta(DateTime utc) =>
    DateFormat('d/M').format(utc.toLocal());

/// Número con hasta 2 decimales y coma decimal.
String formatearNumero(num valor) {
  try {
    return NumberFormat('##0.##', 'es').format(valor);
  } catch (_) {
    return valor.toStringAsFixed(2);
  }
}

/// Instante UTC en ISO 8601 con `Z` (lo que espera la API).
String aIsoUtc(DateTime instante) => instante.toUtc().toIso8601String();

/// Fecha `yyyy-MM-dd` (recurrencia).
String aFechaIso(DateTime fecha) => DateFormat('yyyy-MM-dd').format(fecha);

/// Fecha y hora locales cortas, sin año (`16 nov, 19:12`).
String formatearFechaHoraCorta(DateTime utc) {
  final local = utc.toLocal();
  try {
    return DateFormat('d MMM, HH:mm', 'es').format(local);
  } catch (_) {
    return DateFormat('MM-dd HH:mm').format(local);
  }
}
