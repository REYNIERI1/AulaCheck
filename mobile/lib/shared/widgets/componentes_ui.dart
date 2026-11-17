import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/config/textos.dart';
import '../../core/theme/app_theme.dart';
import '../../features/auth/presentation/sesion_controller.dart';

/// Colores de azulejo (fondo pastel + ícono) por módulo.
class ColorAzulejo {
  const ColorAzulejo(this.fondo, this.icono, this.fondoOscuro);
  final Color fondo;
  final Color icono;
  final Color fondoOscuro;

  Color fondoEn(Brightness b) => b == Brightness.dark ? fondoOscuro : fondo;

  static const azul = ColorAzulejo(
    Color(0xFFE3ECFD),
    Paleta.azul,
    Color(0xFF223457),
  );
  static const verde = ColorAzulejo(
    Color(0xFFDFF3E8),
    Paleta.verde,
    Color(0xFF1B3A2B),
  );
  static const ambar = ColorAzulejo(
    Color(0xFFFDF0D8),
    Color(0xFFB9770E),
    Color(0xFF45381C),
  );
  static const rojo = ColorAzulejo(
    Color(0xFFFBE2E2),
    Paleta.rojo,
    Color(0xFF45232A),
  );
  static const violeta = ColorAzulejo(
    Color(0xFFEBE3FA),
    Color(0xFF6B46C1),
    Color(0xFF30284A),
  );
  static const cian = ColorAzulejo(
    Color(0xFFDDF3F7),
    Color(0xFF0E8EA3),
    Color(0xFF1B3A41),
  );
}

/// Ícono sobre un cuadrado redondeado de fondo pastel.
class IconoAzulejo extends StatelessWidget {
  const IconoAzulejo(
    this.icono, {
    super.key,
    this.color = ColorAzulejo.azul,
    this.tamano = 44,
  });

  final IconData icono;
  final ColorAzulejo color;
  final double tamano;

  @override
  Widget build(BuildContext context) {
    final b = Theme.of(context).brightness;
    final ic = b == Brightness.dark
        ? Colors.white.withValues(alpha: 0.9)
        : color.icono;
    return ExcludeSemantics(
      child: Container(
        width: tamano,
        height: tamano,
        decoration: BoxDecoration(
          color: color.fondoEn(b),
          borderRadius: BorderRadius.circular(tamano * 0.3),
        ),
        child: Icon(icono, color: ic, size: tamano * 0.55),
      ),
    );
  }
}

/// Tarjeta de indicador (rejillas 2×2): azulejo + etiqueta + cifra grande.
/// `verde: true` usa el fondo verde suave (porcentaje de asistencia).
class TarjetaIndicador extends StatelessWidget {
  const TarjetaIndicador({
    super.key,
    required this.etiqueta,
    required this.valor,
    required this.icono,
    this.color = ColorAzulejo.azul,
    this.verde = false,
    this.onTap,
    this.compacta = false,
  });

  /// Versión pequeña para filas de tres tarjetas.
  final bool compacta;

  final String etiqueta;
  final String valor;
  final IconData icono;
  final ColorAzulejo color;
  final bool verde;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final oscuro = tema.brightness == Brightness.dark;
    final fondo = verde
        ? (oscuro ? const Color(0xFF173226) : const Color(0xFFE6F6EC))
        : null;
    return Card(
      color: fondo,
      child: Semantics(
        button: onTap != null,
        label: '$etiqueta: $valor',
        excludeSemantics: true,
        child: InkWell(
          onTap: onTap,
          child: Padding(
            padding: EdgeInsets.all(compacta ? 10 : 14),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisSize: MainAxisSize.min,
              children: [
                IconoAzulejo(
                  icono,
                  color: verde ? ColorAzulejo.verde : color,
                  tamano: compacta ? 36 : 44,
                ),
                SizedBox(height: compacta ? 6 : 10),
                Text(
                  etiqueta,
                  style:
                      (compacta
                              ? tema.textTheme.bodySmall
                              : tema.textTheme.bodyMedium)
                          ?.copyWith(color: tema.colorScheme.onSurfaceVariant),
                ),
                FittedBox(
                  fit: BoxFit.scaleDown,
                  alignment: Alignment.centerLeft,
                  child: Text(
                    valor,
                    style: TextStyle(
                      fontSize: compacta ? 28 : 34,
                      height: 1.15,
                      fontWeight: FontWeight.w800,
                      color: verde ? Paleta.verde : tema.colorScheme.primary,
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

/// Acceso rápido: azulejo + etiqueta centrados.
class TarjetaAcceso extends StatelessWidget {
  const TarjetaAcceso({
    super.key,
    required this.etiqueta,
    required this.icono,
    required this.onTap,
    this.color = ColorAzulejo.azul,
  });

  final String etiqueta;
  final IconData icono;
  final VoidCallback onTap;
  final ColorAzulejo color;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Semantics(
        button: true,
        label: etiqueta,
        excludeSemantics: true,
        child: InkWell(
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 48),
            child: Padding(
              padding: const EdgeInsets.symmetric(vertical: 14, horizontal: 8),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  IconoAzulejo(icono, color: color),
                  const SizedBox(height: 8),
                  Text(
                    etiqueta,
                    textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.labelLarge,
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Fila de lista: azulejo + título + subtítulo + (trailing | chevron), en tarjeta.
class FilaLista extends StatelessWidget {
  const FilaLista({
    super.key,
    required this.titulo,
    required this.icono,
    this.subtitulo,
    this.color = ColorAzulejo.azul,
    this.trailing,
    this.onTap,
    this.semantica,
  });

  final String titulo;
  final String? subtitulo;
  final IconData icono;
  final ColorAzulejo color;
  final Widget? trailing;
  final VoidCallback? onTap;
  final String? semantica;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Card(
      child: Semantics(
        button: onTap != null,
        container: true,
        label: semantica ?? [titulo, ?subtitulo].join('. '),
        excludeSemantics: true,
        child: InkWell(
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 56),
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Row(
                children: [
                  IconoAzulejo(icono, color: color),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(titulo, style: tema.textTheme.titleSmall),
                        if (subtitulo != null)
                          Text(
                            subtitulo!,
                            style: tema.textTheme.bodySmall?.copyWith(
                              color: tema.colorScheme.onSurfaceVariant,
                            ),
                          ),
                      ],
                    ),
                  ),
                  if (trailing != null) ...[
                    const SizedBox(width: 8),
                    Flexible(child: trailing!),
                  ],
                  if (onTap != null)
                    Icon(
                      Icons.chevron_right_rounded,
                      color: tema.colorScheme.primary,
                    ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// Iniciales de un nombre (máximo 2).
String iniciales(String nombre) {
  final p = nombre
      .replaceAll(RegExp(r'\[[^\]]*\]'), '')
      .trim()
      .split(RegExp(r'\s+'))
      .where((s) => s.isNotEmpty)
      .toList();
  if (p.isEmpty) return '?';
  final a = p.first[0];
  final b = p.length > 1 ? p[1][0] : '';
  return (a + b).toUpperCase();
}

/// Avatar circular con iniciales.
class AvatarIniciales extends StatelessWidget {
  const AvatarIniciales(this.nombre, {super.key, this.tamano = 52});
  final String nombre;
  final double tamano;

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: Container(
        width: tamano,
        height: tamano,
        alignment: Alignment.center,
        decoration: BoxDecoration(
          shape: BoxShape.circle,
          color: Colors.white.withValues(alpha: 0.22),
          border: Border.all(
            color: Colors.white.withValues(alpha: 0.6),
            width: 2,
          ),
        ),
        child: Text(
          iniciales(nombre),
          style: TextStyle(
            color: Colors.white,
            fontWeight: FontWeight.w700,
            fontSize: tamano * 0.34,
          ),
        ),
      ),
    );
  }
}

/// Cabecera azul con esquinas inferiores redondeadas: avatar con iniciales,
/// rol (grande) y saludo "Hola, (nombre)". Sin campana (no hay notificaciones).
class CabeceraRol extends ConsumerWidget {
  const CabeceraRol({super.key, this.rol});

  /// Texto del rol; por defecto, el del usuario de la sesión.
  final String? rol;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final u = ref.watch(usuarioActualProvider);
    final nombre = u?.nombreCompleto ?? '';
    final texto = rol ?? u?.rol?.valorApi ?? Textos.appNombre;
    final oscuro = Theme.of(context).brightness == Brightness.dark;
    // La cabecera es decorativa y su texto completo va en la etiqueta de
    // accesibilidad: el texto visible se limita a 1,3x para no ocupar la pantalla.
    final escala = MediaQuery.textScalerOf(context);
    return MediaQuery(
      data: MediaQuery.of(context)
          .copyWith(textScaler: escala.clamp(maxScaleFactor: 1.3)),
      child: Semantics(
        container: true,
        label: '$texto. ${Textos.bienvenida(nombre)}',
        excludeSemantics: true,
        child: Container(
          key: const Key('cabecera_rol'),
          width: double.infinity,
          padding: EdgeInsets.fromLTRB(
            20,
            MediaQuery.paddingOf(context).top + 16,
            20,
            24,
          ),
          decoration: BoxDecoration(
            color: oscuro ? Paleta.tarjetaOscura : Paleta.azul,
            borderRadius: const BorderRadius.vertical(
              bottom: Radius.circular(28),
            ),
          ),
          child: Row(
            children: [
              AvatarIniciales(nombre),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      texto,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: Theme.of(context).textTheme.headlineSmall
                          ?.copyWith(
                            color: Colors.white,
                            fontWeight: FontWeight.w800,
                          ),
                    ),
                    Text(
                      Textos.bienvenida(nombre),
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: Theme.of(context).textTheme.bodyMedium?.copyWith(
                        color: Colors.white.withValues(alpha: 0.9),
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Pastilla verde/ámbar/roja según el porcentaje (≥ 80 verde, ≥ 60 ámbar).
class ChipPorcentaje extends StatelessWidget {
  const ChipPorcentaje(this.texto, {super.key, required this.porcentaje});
  final String texto;
  final double porcentaje;

  static Color colorDe(double p) => p >= 80
      ? Paleta.verde
      : p >= 60
      ? const Color(0xFFB9770E)
      : Paleta.rojo;

  @override
  Widget build(BuildContext context) {
    final c = colorDe(porcentaje);
    final oscuro = Theme.of(context).brightness == Brightness.dark;
    final fg = oscuro ? Color.lerp(c, Colors.white, 0.45)! : c;
    return Semantics(
      label: 'Asistencia $texto',
      excludeSemantics: true,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
        decoration: BoxDecoration(
          color: c.withValues(alpha: oscuro ? 0.22 : 0.12),
          borderRadius: BorderRadius.circular(20),
        ),
        child: Text(
          texto,
          style: TextStyle(
            color: fg,
            fontWeight: FontWeight.w700,
            fontSize: 13,
          ),
        ),
      ),
    );
  }
}

/// Pastilla neutra (estado de una sesión sin porcentaje).
class ChipNeutro extends StatelessWidget {
  const ChipNeutro(this.texto, {super.key, this.icono});
  final String texto;
  final IconData? icono;

  @override
  Widget build(BuildContext context) {
    final e = Theme.of(context).colorScheme;
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: e.onSurface.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(20),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (icono != null) ...[
            Icon(icono, size: 14, color: e.onSurfaceVariant),
            const SizedBox(width: 4),
          ],
          Flexible(
            child: Text(
              texto,
              style: TextStyle(
                color: e.onSurfaceVariant,
                fontWeight: FontWeight.w600,
                fontSize: 12,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Barra de progreso redondeada (0–100).
class BarraProgreso extends StatelessWidget {
  const BarraProgreso({super.key, required this.porcentaje, this.color});
  final double porcentaje;
  final Color? color;

  @override
  Widget build(BuildContext context) {
    final p = porcentaje.clamp(0, 100) / 100;
    final c = color ?? ChipPorcentaje.colorDe(porcentaje);
    return ExcludeSemantics(
      child: ClipRRect(
        borderRadius: BorderRadius.circular(8),
        child: LinearProgressIndicator(
          value: p.toDouble(),
          minHeight: 8,
          color: c,
          backgroundColor: c.withValues(alpha: 0.15),
        ),
      ),
    );
  }
}

/// Segmento de la dona.
class SegmentoDona {
  const SegmentoDona(this.valor, this.color);
  final double valor;
  final Color color;
}

/// Dona de asistencia dibujada con `CustomPainter`; texto central al centro.
class DonaAsistencia extends StatelessWidget {
  const DonaAsistencia({
    super.key,
    required this.segmentos,
    required this.centro,
    this.subtitulo,
    this.tamano = 150,
    this.semantica,
  });

  final List<SegmentoDona> segmentos;
  final String centro;
  final String? subtitulo;
  final double tamano;
  final String? semantica;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final escala = MediaQuery.textScalerOf(context);
    final lado = math.max(tamano, escala.scale(tamano * 0.9));
    return Semantics(
      label: semantica ?? '$centro${subtitulo == null ? '' : ', $subtitulo'}',
      excludeSemantics: true,
      child: SizedBox(
        width: lado,
        height: lado,
        child: Stack(
          alignment: Alignment.center,
          children: [
            CustomPaint(
              size: Size.square(lado),
              painter: _PintorDona(
                segmentos,
                tema.colorScheme.onSurface.withValues(alpha: 0.08),
              ),
            ),
            Padding(
              padding: EdgeInsets.all(lado * 0.22),
              child: FittedBox(
                fit: BoxFit.scaleDown,
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text(
                      centro,
                      style: tema.textTheme.headlineSmall?.copyWith(
                        fontWeight: FontWeight.w800,
                      ),
                    ),
                    if (subtitulo != null)
                      Text(subtitulo!, style: tema.textTheme.bodySmall),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _PintorDona extends CustomPainter {
  _PintorDona(this.segmentos, this.fondo);
  final List<SegmentoDona> segmentos;
  final Color fondo;

  @override
  void paint(Canvas canvas, Size size) {
    final grosor = size.width * 0.09;
    final rect = Rect.fromLTWH(
      grosor / 2,
      grosor / 2,
      size.width - grosor,
      size.height - grosor,
    );
    final pincel = Paint()
      ..style = PaintingStyle.stroke
      ..strokeWidth = grosor
      ..strokeCap = StrokeCap.butt;
    canvas.drawArc(rect, 0, math.pi * 2, false, pincel..color = fondo);
    final total = segmentos.fold<double>(0, (a, s) => a + s.valor);
    if (total <= 0) return;
    var inicio = -math.pi / 2;
    for (final s in segmentos) {
      if (s.valor <= 0) continue;
      final barrido = s.valor / total * math.pi * 2;
      canvas.drawArc(rect, inicio, barrido, false, pincel..color = s.color);
      inicio += barrido;
    }
  }

  @override
  bool shouldRepaint(_PintorDona old) =>
      old.segmentos != segmentos || old.fondo != fondo;
}

/// Título de sección (semántica de encabezado).
class TituloBloque extends StatelessWidget {
  const TituloBloque(this.texto, {super.key, this.accion});
  final String texto;
  final Widget? accion;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(top: 16, bottom: 8),
      child: Row(
        children: [
          ExcludeSemantics(
            child: Container(
              width: 4,
              height: 20,
              margin: const EdgeInsets.only(right: 8),
              decoration: BoxDecoration(
                color: Theme.of(context).colorScheme.primary,
                borderRadius: BorderRadius.circular(2),
              ),
            ),
          ),
          Expanded(
            child: Semantics(
              header: true,
              child: Text(
                texto,
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
          ),
          ?accion,
        ],
      ),
    );
  }
}

/// Rejilla de dos columnas con filas de igual altura (apta para escala 2,0).
class RejillaDos extends StatelessWidget {
  const RejillaDos({super.key, required this.hijos});
  final List<Widget> hijos;

  @override
  Widget build(BuildContext context) {
    final filas = <Widget>[];
    for (var i = 0; i < hijos.length; i += 2) {
      final a = hijos[i];
      final b = i + 1 < hijos.length ? hijos[i + 1] : const SizedBox.shrink();
      filas.add(
        IntrinsicHeight(
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Expanded(child: a),
              const SizedBox(width: 8),
              Expanded(child: b),
            ],
          ),
        ),
      );
    }
    return Column(children: filas);
  }
}

/// Estructura común de los inicios: cabecera azul fija arriba y contenido debajo.
class PaginaConCabecera extends StatelessWidget {
  const PaginaConCabecera({super.key, required this.cuerpo, this.rol});
  final Widget cuerpo;
  final String? rol;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: Column(
        children: [
          CabeceraRol(rol: rol),
          Expanded(child: cuerpo),
        ],
      ),
    );
  }
}

/// Contenido de tarjeta con un azulejo de ícono a la izquierda.
class ConAzulejo extends StatelessWidget {
  const ConAzulejo({
    super.key,
    required this.icono,
    required this.child,
    this.color = ColorAzulejo.azul,
  });

  final IconData icono;
  final ColorAzulejo color;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(16),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          IconoAzulejo(icono, color: color),
          const SizedBox(width: 12),
          Expanded(child: child),
        ],
      ),
    );
  }
}
