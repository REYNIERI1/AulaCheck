import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/config/textos_docente.dart';

/// `dd/MM/yyyy` -> fecha local (sin hora), o `null` si no es válida.
DateTime? parsearFecha(String? t) {
  final m = RegExp(r'^(\d{1,2})/(\d{1,2})/(\d{4})$')
      .firstMatch((t ?? '').trim());
  if (m == null) return null;
  final d = int.parse(m.group(1)!);
  final mes = int.parse(m.group(2)!);
  final a = int.parse(m.group(3)!);
  final f = DateTime(a, mes, d);
  return (f.year == a && f.month == mes && f.day == d) ? f : null;
}

/// `HH:mm` (00–23, 00–59), o `null` si no es válida.
TimeOfDay? parsearHora(String? t) {
  final m = RegExp(r'^(\d{1,2}):(\d{2})$').firstMatch((t ?? '').trim());
  if (m == null) return null;
  final h = int.parse(m.group(1)!);
  final min = int.parse(m.group(2)!);
  return (h > 23 || min > 59) ? null : TimeOfDay(hour: h, minute: min);
}

String _dos(int n) => n.toString().padLeft(2, '0');
String textoFecha(DateTime f) => '${_dos(f.day)}/${_dos(f.month)}/${f.year}';
String textoHora(TimeOfDay h) => '${_dos(h.hour)}:${_dos(h.minute)}';

/// Entero opcional dentro de un rango. Devuelve el mensaje de error o `null`.
String? validarEntero(
  String? t, {
  required int min,
  required int max,
  required String mensaje,
  bool obligatorio = true,
}) {
  final s = (t ?? '').trim();
  if (s.isEmpty) return obligatorio ? mensaje : null;
  final n = int.tryParse(s);
  return (n == null || n < min || n > max) ? mensaje : null;
}

/// Decimal opcional 0–100 (acepta coma o punto).
double? parsearDecimal(String? t) =>
    double.tryParse((t ?? '').trim().replaceAll(',', '.'));

String? validarPorcentaje(String? t, {bool obligatorio = false}) {
  final s = (t ?? '').trim();
  if (s.isEmpty) return obligatorio ? TD.vPorcentaje : null;
  final n = parsearDecimal(s);
  return (n == null || n < 0 || n > 100) ? TD.vPorcentaje : null;
}

/// Campo de fecha: se puede escribir (`dd/MM/aaaa`) o elegir con el calendario.
class CampoFecha extends StatelessWidget {
  const CampoFecha({
    super.key,
    required this.controller,
    required this.etiqueta,
    this.errorServidor,
    this.enabled = true,
    this.obligatorio = true,
  });

  /// Si es `false`, se acepta vacío (p. ej. filtros de rango).
  final bool obligatorio;

  final TextEditingController controller;
  final String etiqueta;
  final String? errorServidor;
  final bool enabled;

  @override
  Widget build(BuildContext context) {
    return TextFormField(
      controller: controller,
      enabled: enabled,
      keyboardType: TextInputType.datetime,
      decoration: InputDecoration(
        labelText: etiqueta,
        hintText: 'dd/mm/aaaa',
        errorMaxLines: 4,
        suffixIcon: IconButton(
          tooltip: 'Elegir $etiqueta',
          icon: const Icon(Icons.calendar_today),
          onPressed: !enabled
              ? null
              : () async {
                  final hoy = DateTime.now();
                  final inicial = parsearFecha(controller.text) ?? hoy;
                  final f = await showDatePicker(
                    context: context,
                    initialDate: inicial,
                    firstDate: DateTime(hoy.year - 1),
                    lastDate: DateTime(hoy.year + 2),
                  );
                  if (f != null) controller.text = textoFecha(f);
                },
        ),
      ),
      validator: (v) {
        if (!obligatorio && (v ?? '').trim().isEmpty) return errorServidor;
        return parsearFecha(v) == null ? TD.vFechaObligatoria : errorServidor;
      },
    );
  }
}

/// Campo de hora: se puede escribir (`HH:mm`) o elegir con el reloj.
class CampoHora extends StatelessWidget {
  const CampoHora({
    super.key,
    required this.controller,
    required this.etiqueta,
    this.errorServidor,
    this.enabled = true,
  });

  final TextEditingController controller;
  final String etiqueta;
  final String? errorServidor;
  final bool enabled;

  @override
  Widget build(BuildContext context) {
    return TextFormField(
      controller: controller,
      enabled: enabled,
      keyboardType: TextInputType.datetime,
      decoration: InputDecoration(
        labelText: etiqueta,
        hintText: 'HH:mm',
        errorMaxLines: 4,
        suffixIcon: IconButton(
          tooltip: 'Elegir $etiqueta',
          icon: const Icon(Icons.access_time),
          onPressed: !enabled
              ? null
              : () async {
                  final h = await showTimePicker(
                    context: context,
                    initialTime:
                        parsearHora(controller.text) ??
                        const TimeOfDay(hour: 8, minute: 0),
                  );
                  if (h != null) controller.text = textoHora(h);
                },
        ),
      ),
      validator: (v) =>
          parsearHora(v) == null ? TD.vHoraObligatoria : errorServidor,
    );
  }
}

/// Campo numérico entero.
class CampoEntero extends StatelessWidget {
  const CampoEntero({
    super.key,
    required this.controller,
    required this.etiqueta,
    required this.validator,
    this.ayuda,
    this.enabled = true,
    this.decimal = false,
  });

  final TextEditingController controller;
  final String etiqueta;
  final String? ayuda;
  final FormFieldValidator<String> validator;
  final bool enabled;
  final bool decimal;

  @override
  Widget build(BuildContext context) {
    return TextFormField(
      controller: controller,
      enabled: enabled,
      keyboardType: TextInputType.numberWithOptions(decimal: decimal),
      inputFormatters: [
        FilteringTextInputFormatter.allow(
          RegExp(decimal ? r'[0-9.,]' : r'[0-9-]'),
        ),
      ],
      decoration: InputDecoration(
        labelText: etiqueta,
        helperText: ayuda,
        helperMaxLines: 4,
        errorMaxLines: 4,
      ),
      validator: validator,
    );
  }
}

/// Aviso de error general de un formulario.
class ErrorFormulario extends StatelessWidget {
  const ErrorFormulario(
    this.mensaje, {
    super.key = const Key('formulario_error'),
  });
  final String mensaje;

  @override
  Widget build(BuildContext context) {
    final e = Theme.of(context).colorScheme;
    return Semantics(
      liveRegion: true,
      child: Container(
        margin: const EdgeInsets.symmetric(vertical: 8),
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: e.errorContainer,
          borderRadius: BorderRadius.circular(12),
        ),
        child: Text(mensaje, style: TextStyle(color: e.onErrorContainer)),
      ),
    );
  }
}
