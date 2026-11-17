import 'package:flutter/material.dart';

/// Ilustración decorativa del login: edificio institucional con árboles y cielo,
/// dibujada con código (sin imágenes ni paquetes). No tiene semántica.
class IlustracionCampus extends StatelessWidget {
  const IlustracionCampus({super.key, this.alto = 150});
  final double alto;

  @override
  Widget build(BuildContext context) {
    final oscuro = Theme.of(context).brightness == Brightness.dark;
    return ExcludeSemantics(
      child: SizedBox(
        key: const Key('login_ilustracion'),
        height: alto,
        width: double.infinity,
        child: CustomPaint(painter: _PintorCampus(oscuro)),
      ),
    );
  }
}

class _PintorCampus extends CustomPainter {
  _PintorCampus(this.oscuro);
  final bool oscuro;

  @override
  void paint(Canvas canvas, Size s) {
    final w = s.width;
    final h = s.height;
    final p = Paint();

    // Cielo.
    p.shader = LinearGradient(
      begin: Alignment.topCenter,
      end: Alignment.bottomCenter,
      colors: oscuro
          ? const [Color(0xFF16233F), Color(0xFF24365C)]
          : const [Color(0xFFDCE8FD), Color(0xFFF4F7FC)],
    ).createShader(Rect.fromLTWH(0, 0, w, h));
    canvas.drawRRect(
      RRect.fromRectAndRadius(
        Rect.fromLTWH(0, 0, w, h),
        const Radius.circular(20),
      ),
      p,
    );
    p.shader = null;

    // Sol / luna.
    p.color = oscuro ? const Color(0xFFE8EEFF) : const Color(0xFFFFE08A);
    canvas.drawCircle(Offset(w * 0.86, h * 0.2), h * 0.09, p);

    // Nubes.
    p.color = Colors.white.withValues(alpha: oscuro ? 0.12 : 0.85);
    void nube(double x, double y, double r) {
      canvas.drawCircle(Offset(x, y), r, p);
      canvas.drawCircle(Offset(x + r * 1.1, y + r * 0.2), r * 0.8, p);
      canvas.drawCircle(Offset(x - r * 1.0, y + r * 0.25), r * 0.7, p);
    }

    nube(w * 0.16, h * 0.24, h * 0.07);
    nube(w * 0.62, h * 0.14, h * 0.05);

    // Suelo.
    final suelo = h * 0.84;
    p.color = oscuro ? const Color(0xFF1C3B2C) : const Color(0xFFBFE3C8);
    canvas.drawRRect(
      RRect.fromRectAndCorners(
        Rect.fromLTWH(0, suelo, w, h - suelo),
        bottomLeft: const Radius.circular(20),
        bottomRight: const Radius.circular(20),
      ),
      p,
    );

    // Edificio.
    final cx = w / 2;
    final ancho = w * 0.46;
    final alto = h * 0.46;
    final base = suelo;
    final paredes = oscuro ? const Color(0xFF3B4C73) : const Color(0xFFFFFFFF);
    final sombra = oscuro ? const Color(0xFF2B3A5C) : const Color(0xFFD7E2F7);
    const azul = Color(0xFF1E5BD8);

    p.color = paredes;
    canvas.drawRect(Rect.fromLTWH(cx - ancho / 2, base - alto, ancho, alto), p);
    // Frontón.
    p.color = azul;
    final fronton = Path()
      ..moveTo(cx - ancho / 2 - 6, base - alto)
      ..lineTo(cx, base - alto - h * 0.17)
      ..lineTo(cx + ancho / 2 + 6, base - alto)
      ..close();
    canvas.drawPath(fronton, p);
    // Reloj.
    p.color = Colors.white;
    canvas.drawCircle(Offset(cx, base - alto - h * 0.07), h * 0.045, p);
    p
      ..color = azul
      ..style = PaintingStyle.stroke
      ..strokeWidth = 1.5;
    canvas.drawLine(
      Offset(cx, base - alto - h * 0.07),
      Offset(cx, base - alto - h * 0.1),
      p,
    );
    canvas.drawLine(
      Offset(cx, base - alto - h * 0.07),
      Offset(cx + h * 0.025, base - alto - h * 0.07),
      p,
    );
    p.style = PaintingStyle.fill;

    // Columnas.
    p.color = sombra;
    const n = 5;
    final paso = ancho / (n + 1);
    for (var i = 1; i <= n; i++) {
      canvas.drawRect(
        Rect.fromLTWH(
          cx - ancho / 2 + paso * i - 4,
          base - alto + 6,
          8,
          alto - 6,
        ),
        p,
      );
    }
    // Puerta.
    p.color = azul;
    canvas.drawRRect(
      RRect.fromRectAndCorners(
        Rect.fromLTWH(cx - 11, base - alto * 0.5, 22, alto * 0.5),
        topLeft: const Radius.circular(11),
        topRight: const Radius.circular(11),
      ),
      p,
    );
    // Escalones.
    p.color = sombra;
    canvas.drawRect(
      Rect.fromLTWH(cx - ancho / 2 - 8, base - 4, ancho + 16, 4),
      p,
    );
    canvas.drawRect(Rect.fromLTWH(cx - ancho / 2 - 16, base, ancho + 32, 4), p);

    // Árboles.
    void arbol(double x, double e) {
      p.color = oscuro ? const Color(0xFF5A4636) : const Color(0xFF8B6B4A);
      canvas.drawRect(
        Rect.fromLTWH(x - 3 * e, suelo - 22 * e, 6 * e, 22 * e),
        p,
      );
      p.color = oscuro ? const Color(0xFF2E7D4F) : const Color(0xFF3FAE6A);
      canvas.drawCircle(Offset(x, suelo - 34 * e), 17 * e, p);
      canvas.drawCircle(Offset(x - 12 * e, suelo - 26 * e), 12 * e, p);
      canvas.drawCircle(Offset(x + 12 * e, suelo - 26 * e), 12 * e, p);
    }

    final e = (h / 150).clamp(0.7, 1.3);
    arbol(w * 0.1, e);
    arbol(w * 0.22, e * 0.8);
    arbol(w * 0.78, e * 0.8);
    arbol(w * 0.9, e);
  }

  @override
  bool shouldRepaint(_PintorCampus old) => old.oscuro != oscuro;
}
