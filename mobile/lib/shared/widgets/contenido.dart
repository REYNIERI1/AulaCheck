import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/network/error_app.dart';
import '../../core/network/mapeo_errores.dart';
import '../../core/theme/app_theme.dart';
import 'estados.dart';

/// Centra el contenido con un ancho máximo de 600 dp.
class ContenidoCentrado extends StatelessWidget {
  const ContenidoCentrado({super.key, required this.child});
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Align(
      alignment: Alignment.topCenter,
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: AppTheme.anchoMaximo),
        child: child,
      ),
    );
  }
}

/// Lista con pull-to-refresh y estados de carga, vacío y error.
/// `encabezado` se muestra siempre (p. ej. el distintivo de datos simulados).
class ListaAsync<T> extends StatelessWidget {
  const ListaAsync({
    super.key,
    required this.valor,
    required this.onRefrescar,
    required this.onReintentar,
    required this.construir,
    required this.esVacio,
    required this.mensajeVacio,
    this.encabezado = const [],
    this.vacio,
    this.centrarVacio = true,
  });

  /// Si es `false`, el encabezado queda fijo arriba y el estado vacío debajo.
  final bool centrarVacio;

  /// Estado vacío propio (p. ej. con un botón de acción). Por defecto, un
  /// [EstadoVacio] con [mensajeVacio].
  final Widget Function()? vacio;

  final AsyncValue<T> valor;
  final Future<void> Function() onRefrescar;
  final VoidCallback onReintentar;
  final List<Widget> Function(T datos) construir;
  final bool Function(T datos) esVacio;
  final String mensajeVacio;
  final List<Widget> encabezado;

  @override
  Widget build(BuildContext context) {
    final v = valor;
    final List<Widget> cuerpo;
    var mostrandoVacio = false;
    if (v.isLoading && (v.hasError || !v.hasValue)) {
      // Carga inicial o reintento tras un error.
      cuerpo = const [EstadoCargando()];
    } else if (v.hasError) {
      final err = mapearError(v.error!);
      cuerpo = err.visible
          ? [EstadoError(mensaje: err.mensaje, onReintentar: onReintentar)]
          : const <Widget>[];
    } else {
      final d = v.requireValue;
      if (esVacio(d)) {
        mostrandoVacio = true;
        cuerpo = [vacio?.call() ?? EstadoVacio(mensaje: mensajeVacio)];
      } else {
        cuerpo = construir(d);
      }
    }
    return RefreshIndicator(
      onRefresh: onRefrescar,
      // Listas cortas: se construyen completas (sin carga perezosa), lo que
      // evita saltos al hacer scroll y facilita las pruebas.
      child: LayoutBuilder(
        builder: (context, caja) => SingleChildScrollView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(AppTheme.espacio * 2),
          child: ConstrainedBox(
            // Con el estado vacío, el contenido se centra en el espacio disponible.
            constraints: BoxConstraints(
              minHeight: (mostrandoVacio && centrarVacio)
                  ? (caja.maxHeight - AppTheme.espacio * 4).clamp(0, 1e9)
                  : 0,
            ),
            child: Column(
              mainAxisAlignment: (mostrandoVacio && centrarVacio)
                  ? MainAxisAlignment.center
                  : MainAxisAlignment.start,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                for (final w in [...encabezado, ...cuerpo])
                  ContenidoCentrado(child: w),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Atajo para extraer el mensaje de cualquier error.
String mensajeDe(Object e) {
  final err = e is ErrorApp ? e : mapearError(e);
  return err.mensaje;
}

/// Sección asíncrona incrustada en otra lista (sin scroll propio): carga,
/// error con "Reintentar", vacío y datos. `nombre` distingue sus `Key`s
/// (`cargando_<nombre>`, `error_<nombre>`, `vacio_<nombre>`).
class SeccionAsync<T> extends StatelessWidget {
  const SeccionAsync({
    super.key,
    required this.nombre,
    required this.valor,
    required this.onReintentar,
    required this.construir,
    this.esVacio,
    this.mensajeVacio = '',
    this.iconoVacio = Icons.inbox_rounded,
  });

  final IconData iconoVacio;

  final String nombre;
  final AsyncValue<T> valor;
  final VoidCallback onReintentar;
  final Widget Function(T datos) construir;
  final bool Function(T datos)? esVacio;
  final String mensajeVacio;

  @override
  Widget build(BuildContext context) {
    final v = valor;
    if (v.isLoading && (v.hasError || !v.hasValue)) {
      return EstadoCargando(key: Key('cargando_$nombre'));
    }
    if (v.hasError) {
      final err = mapearError(v.error!);
      if (!err.visible) return const SizedBox.shrink();
      return EstadoError(
        key: Key('error_$nombre'),
        mensaje: err.mensaje,
        onReintentar: onReintentar,
      );
    }
    final d = v.requireValue;
    if (esVacio != null && esVacio!(d)) {
      return EstadoVacio(
        key: Key('vacio_$nombre'),
        mensaje: mensajeVacio,
        compacto: true,
        icono: iconoVacio,
      );
    }
    return construir(d);
  }
}
