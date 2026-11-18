import 'package:flutter/material.dart';

import '../../core/theme/app_theme.dart';
import 'componentes_ui.dart';

/// Tarjeta héroe: degradado verde `#0B7A3B → #1FA463`, texto blanco, esquinas de
/// 20 dp. Muestra la métrica principal de cada inicio (solo con datos reales).
class TarjetaHero extends StatelessWidget {
  const TarjetaHero({
    super.key,
    required this.etiqueta,
    required this.cifra,
    this.subtitulo,
    this.icono,
    this.accion,
    this.cifraKey,
  });

  /// Texto pequeño sobre la cifra.
  final String etiqueta;

  /// Cifra grande (puede ser texto, p. ej. "2 asignaturas · 14 estudiantes").
  final String cifra;
  final String? subtitulo;
  final IconData? icono;

  /// Acción integrada (p. ej. un botón blanco).
  final Widget? accion;

  /// `Key` del texto de la cifra.
  final Key? cifraKey;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final oscuro = tema.brightness == Brightness.dark;
    return Semantics(
      container: true,
      label: [etiqueta, cifra, ?subtitulo].join('. '),
      child: Container(
        width: double.infinity,
        padding: const EdgeInsets.all(18),
        decoration: BoxDecoration(
          borderRadius: BorderRadius.circular(20),
          gradient: LinearGradient(
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
            colors: oscuro
                ? const [Color(0xFF0B4D2A), Color(0xFF0E6B38)]
                : const [Paleta.marca, Paleta.verde],
          ),
          boxShadow: const [
            BoxShadow(
              color: Color(0x400B7A3B),
              blurRadius: 14,
              offset: Offset(0, 6),
            ),
          ],
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                if (icono != null) ...[
                  ExcludeSemantics(
                    child: Icon(icono, color: Colors.white, size: 20),
                  ),
                  const SizedBox(width: 8),
                ],
                Expanded(
                  child: Text(
                    etiqueta,
                    style: tema.textTheme.bodyMedium?.copyWith(
                      color: Colors.white.withValues(alpha: 0.92),
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 4),
            FittedBox(
              fit: BoxFit.scaleDown,
              alignment: Alignment.centerLeft,
              child: Text(
                cifra,
                key: cifraKey,
                style: const TextStyle(
                  color: Colors.white,
                  fontSize: 36,
                  height: 1.15,
                  fontWeight: FontWeight.w800,
                ),
              ),
            ),
            if (subtitulo != null)
              Padding(
                padding: const EdgeInsets.only(top: 2),
                child: Text(
                  subtitulo!,
                  style: tema.textTheme.bodyMedium?.copyWith(
                    color: Colors.white.withValues(alpha: 0.92),
                  ),
                ),
              ),
            if (accion != null) ...[const SizedBox(height: 14), accion!],
          ],
        ),
      ),
    );
  }
}

/// Botón blanco con texto verde, para usar dentro de una [TarjetaHero].
class BotonHero extends StatelessWidget {
  const BotonHero({
    super.key,
    required this.texto,
    required this.icono,
    required this.onPressed,
  });

  final String texto;
  final IconData icono;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: double.infinity,
      child: FilledButton.icon(
        onPressed: onPressed,
        style: FilledButton.styleFrom(
          backgroundColor: Colors.white,
          foregroundColor: Paleta.marca,
        ),
        icon: Icon(icono),
        label: Text(texto),
      ),
    );
  }
}

/// Estado vacío atractivo: círculo verde suave con un ícono grande, título
/// opcional, texto, línea de ayuda y un botón verde de acción útil.
/// `decoracion` reemplaza al círculo (p. ej. dona y barras fantasma).
class EstadoVacioIlustrado extends StatelessWidget {
  const EstadoVacioIlustrado({
    super.key,
    required this.mensaje,
    this.icono = Icons.inbox_rounded,
    this.titulo,
    this.ayuda,
    this.etiquetaAccion,
    this.iconoAccion = Icons.add_rounded,
    this.onAccion,
    this.compacto = false,
    this.decoracion,
    this.claveAccion,
  });

  final String mensaje;
  final IconData icono;
  final String? titulo;
  final String? ayuda;
  final String? etiquetaAccion;
  final IconData iconoAccion;
  final VoidCallback? onAccion;
  final bool compacto;
  final Widget? decoracion;
  final Key? claveAccion;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final primario = tema.colorScheme.primary;
    final alinear = compacto ? TextAlign.start : TextAlign.center;
    final boton = (etiquetaAccion != null && onAccion != null)
        ? FilledButton.icon(
            key: claveAccion,
            onPressed: onAccion,
            icon: Icon(iconoAccion),
            label: Text(etiquetaAccion!),
          )
        : null;
    final textos = <Widget>[
      if (titulo != null)
        Text(titulo!, textAlign: alinear, style: tema.textTheme.titleMedium),
      Text(
        mensaje,
        textAlign: alinear,
        style: compacto ? tema.textTheme.bodyMedium : tema.textTheme.bodyLarge,
      ),
      if (ayuda != null)
        Padding(
          padding: const EdgeInsets.only(top: 4),
          child: Text(
            ayuda!,
            textAlign: alinear,
            style: tema.textTheme.bodySmall?.copyWith(
              color: tema.colorScheme.onSurfaceVariant,
            ),
          ),
        ),
    ];
    if (compacto) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 4),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            IconoAzulejo(icono, tamano: 40),
            const SizedBox(width: 12),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  ...textos,
                  if (boton != null)
                    Padding(
                      padding: const EdgeInsets.only(top: 8),
                      child: boton,
                    ),
                ],
              ),
            ),
          ],
        ),
      );
    }
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 24),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          decoracion ??
              ExcludeSemantics(
                child: Container(
                  width: 96,
                  height: 96,
                  decoration: BoxDecoration(
                    shape: BoxShape.circle,
                    color: primario.withValues(alpha: 0.12),
                  ),
                  child: Icon(icono, size: 48, color: primario),
                ),
              ),
          const SizedBox(height: 16),
          ...textos,
          if (boton != null) ...[const SizedBox(height: 16), boton],
        ],
      ),
    );
  }
}

/// Dona y barras "fantasma" en verde claro, puramente decorativas (sin cifras).
class IlustracionEstadisticas extends StatelessWidget {
  const IlustracionEstadisticas({super.key});

  @override
  Widget build(BuildContext context) {
    final c = Theme.of(context).colorScheme.primary;
    return ExcludeSemantics(
      child: SizedBox(
        key: const Key('ilustracion_estadisticas'),
        width: 170,
        height: 96,
        child: Row(
          mainAxisAlignment: MainAxisAlignment.center,
          crossAxisAlignment: CrossAxisAlignment.end,
          children: [
            SizedBox(
              width: 84,
              height: 84,
              child: DonaAsistencia(
                tamano: 84,
                centro: '',
                segmentos: [
                  SegmentoDona(55, c.withValues(alpha: 0.35)),
                  SegmentoDona(25, c.withValues(alpha: 0.2)),
                  SegmentoDona(20, c.withValues(alpha: 0.1)),
                ],
              ),
            ),
            const SizedBox(width: 12),
            for (final h in const [30.0, 52.0, 40.0, 70.0])
              Padding(
                padding: const EdgeInsets.only(right: 5),
                child: Container(
                  width: 9,
                  height: h,
                  decoration: BoxDecoration(
                    color: c.withValues(alpha: 0.22),
                    borderRadius: BorderRadius.circular(3),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}
