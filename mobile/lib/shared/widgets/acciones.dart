import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../core/config/textos_docente.dart';
import '../../core/network/error_app.dart';
import '../../core/network/mapeo_errores.dart';
import 'componentes_ui.dart';

/// Muestra un mensaje breve (SnackBar).
void avisar(BuildContext context, String mensaje) {
  final m = ScaffoldMessenger.maybeOf(context);
  m
    ?..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(mensaje)));
}

/// Muestra el mensaje de un error (si es visible) y lo devuelve tipado.
ErrorApp avisarError(BuildContext context, Object error) {
  final e = mapearError(error);
  if (e.visible && context.mounted) avisar(context, e.mensaje);
  return e;
}

/// Quita el SnackBar visible (para que no tape botones al abrir un formulario
/// o un diálogo).
void quitarAvisos(BuildContext context) =>
    ScaffoldMessenger.maybeOf(context)?.removeCurrentSnackBar();

/// Diálogo de confirmación. Devuelve `true` solo si se confirma.
Future<bool> confirmar(
  BuildContext context, {
  required String titulo,
  required String mensaje,
  String textoConfirmar = TD.aceptar,
}) async {
  quitarAvisos(context);
  final ok = await showDialog<bool>(
    context: context,
    builder: (ctx) => AlertDialog(
      key: const Key('dialogo_confirmacion'),
      scrollable: true,
      title: Text(titulo),
      content: Text(mensaje),
      actions: [
        TextButton(
          key: const Key('confirmacion_cancelar'),
          onPressed: () => Navigator.of(ctx).pop(false),
          child: const Text(TD.cancelar),
        ),
        FilledButton(
          key: const Key('confirmacion_aceptar'),
          onPressed: () => Navigator.of(ctx).pop(true),
          child: Text(textoConfirmar),
        ),
      ],
    ),
  );
  return ok == true;
}

/// Botón "Volver": hace pop si puede; si no, va a [respaldo].
class BotonVolver extends StatelessWidget {
  const BotonVolver({super.key, required this.respaldo});
  final String respaldo;

  @override
  Widget build(BuildContext context) {
    return IconButton(
      key: const Key('boton_volver'),
      tooltip: TD.volver,
      icon: const Icon(Icons.arrow_back),
      onPressed: () => context.canPop() ? context.pop() : context.go(respaldo),
    );
  }
}

/// Fila "etiqueta: valor" que se ajusta en varias líneas (sin desbordes).
class DatoEtiquetado extends StatelessWidget {
  const DatoEtiquetado(this.etiqueta, this.valor, {super.key});
  final String etiqueta;
  final String valor;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 2),
      child: Text.rich(
        TextSpan(
          children: [
            TextSpan(
              text: '$etiqueta: ',
              style: TextStyle(color: tema.colorScheme.onSurfaceVariant),
            ),
            TextSpan(
              text: valor,
              style: const TextStyle(fontWeight: FontWeight.w600),
            ),
          ],
        ),
      ),
    );
  }
}

/// Botón de acción a todo el ancho, con texto que se ajusta y 48 dp mínimos.
class BotonAccion extends StatelessWidget {
  const BotonAccion({
    super.key,
    required this.texto,
    required this.icono,
    required this.onPressed,
    this.primario = false,
    this.color,
    this.tono,
  });

  final String texto;
  final IconData icono;
  final VoidCallback? onPressed;
  final bool primario;

  /// Color de relleno (p. ej. rojo para Finalizar). Implica botón relleno.
  final Color? color;

  /// Si se indica, el botón es un azulejo (ícono sobre la etiqueta) de color
  /// suave; se usa en filas de acciones de igual ancho ([FilaAcciones]).
  final ColorAzulejo? tono;

  @override
  Widget build(BuildContext context) {
    if (tono != null) return _azulejo(context, tono!);
    final hijo = Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icono, size: 20),
        const SizedBox(width: 8),
        Flexible(child: Text(texto, textAlign: TextAlign.center)),
      ],
    );
    final estilo = ButtonStyle(
      minimumSize: const WidgetStatePropertyAll(Size(64, 48)),
      padding: const WidgetStatePropertyAll(
        EdgeInsets.symmetric(horizontal: 16, vertical: 8),
      ),
    );
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: (primario || color != null)
          ? FilledButton(
              onPressed: onPressed,
              style: color == null
                  ? estilo
                  : estilo.merge(
                      ButtonStyle(
                        backgroundColor: WidgetStatePropertyAll(color),
                        foregroundColor: const WidgetStatePropertyAll(
                          Colors.white,
                        ),
                      ),
                    ),
              child: hijo,
            )
          : OutlinedButton(onPressed: onPressed, style: estilo, child: hijo),
    );
  }

  Widget _azulejo(BuildContext context, ColorAzulejo t) {
    final b = Theme.of(context).brightness;
    final fg = b == Brightness.dark ? Colors.white : t.icono;
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: FilledButton(
        onPressed: onPressed,
        style: ButtonStyle(
          minimumSize: const WidgetStatePropertyAll(Size(48, 76)),
          padding: const WidgetStatePropertyAll(
            EdgeInsets.symmetric(horizontal: 4, vertical: 8),
          ),
          backgroundColor: WidgetStateProperty.resolveWith(
            (s) => s.contains(WidgetState.disabled)
                ? t.fondoEn(b).withValues(alpha: 0.5)
                : t.fondoEn(b),
          ),
          foregroundColor: WidgetStatePropertyAll(fg),
          elevation: const WidgetStatePropertyAll(0),
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(icono, size: 26),
            const SizedBox(height: 4),
            Text(
              texto,
              textAlign: TextAlign.center,
              maxLines: 3,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
            ),
          ],
        ),
      ),
    );
  }
}

/// Fila de acciones de igual ancho: hasta 3 columnas, con salto de línea.
/// Con texto muy grande baja a 2 o 1 columna para que las etiquetas quepan.
class FilaAcciones extends StatelessWidget {
  const FilaAcciones({super.key, required this.hijos});
  final List<Widget> hijos;

  @override
  Widget build(BuildContext context) {
    if (hijos.isEmpty) return const SizedBox.shrink();
    final escala = MediaQuery.textScalerOf(context).scale(1);
    final maxCols = escala > 1.8 ? 1 : (escala > 1.3 ? 2 : 3);
    final cols = hijos.length < maxCols ? hijos.length : maxCols;
    return LayoutBuilder(
      builder: (context, c) {
        const sep = 8.0;
        final w = (c.maxWidth - sep * (cols - 1)) / cols;
        return Wrap(
          spacing: sep,
          children: [for (final h in hijos) SizedBox(width: w, child: h)],
        );
      },
    );
  }
}

/// Error en un diálogo (más visible que un SnackBar; p. ej. el margen pendiente
/// o un conflicto de estado).
Future<void> mostrarErrorDialogo(BuildContext context, ErrorApp error) async {
  if (!error.visible) return;
  await showDialog<void>(
    context: context,
    builder: (ctx) => AlertDialog(
      key: const Key('dialogo_error'),
      scrollable: true,
      icon: const Icon(Icons.error_outline),
      content: Text(error.mensaje, key: const Key('dialogo_error_mensaje')),
      actions: [
        FilledButton(
          key: const Key('dialogo_error_cerrar'),
          onPressed: () => Navigator.of(ctx).pop(),
          child: const Text(TD.cerrar),
        ),
      ],
    ),
  );
}
