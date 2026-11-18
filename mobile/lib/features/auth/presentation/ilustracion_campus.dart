import 'package:flutter/material.dart';

/// Ilustración decorativa del login: edificio UTH con árboles y colinas verdes,
/// dibujada con código (sin imágenes ni paquetes). No tiene semántica.
class IlustracionCampus extends StatelessWidget {
  const IlustracionCampus({super.key, this.alto = 170});
  final double alto;

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: SizedBox(
        key: const Key('login_ilustracion'),
        height: alto,
        width: double.infinity,
        child: CustomPaint(painter: _PintorCampus()),
      ),
    );
  }
}

class _PintorCampus extends CustomPainter {
  @override
  void paint(Canvas canvas, Size s) {
    final w = s.width;
    final h = s.height;
    final p = Paint();
    const verde = Color(0xFF0B7A3B);
    const acento = Color(0xFF1FA463);

    // Nubes.
    p.color = const Color(0xFFDDF2E6);
    void nube(double x, double y, double r) {
      canvas.drawCircle(Offset(x, y), r, p);
      canvas.drawCircle(Offset(x + r * 1.1, y + r * 0.25), r * 0.8, p);
      canvas.drawCircle(Offset(x - r * 1.0, y + r * 0.3), r * 0.7, p);
    }

    nube(w * 0.17, h * 0.2, h * 0.07);
    nube(w * 0.8, h * 0.12, h * 0.08);

    // Colinas.
    p.color = const Color(0xFFD3EEDD);
    canvas.drawPath(
      Path()
        ..moveTo(0, h * 0.5)
        ..quadraticBezierTo(w * 0.15, h * 0.3, w * 0.4, h * 0.6)
        ..lineTo(w * 0.4, h)
        ..lineTo(0, h)
        ..close(),
      p,
    );
    p.color = const Color(0xFFB9E3C8);
    canvas.drawPath(
      Path()
        ..moveTo(w, h * 0.42)
        ..quadraticBezierTo(w * 0.88, h * 0.3, w * 0.6, h * 0.62)
        ..lineTo(w * 0.6, h)
        ..lineTo(w, h)
        ..close(),
      p,
    );
    // Suelo.
    final suelo = h * 0.84;
    p.color = const Color(0xFF8FD16B);
    canvas.drawPath(
      Path()
        ..moveTo(0, suelo)
        ..quadraticBezierTo(w * 0.5, suelo - h * 0.06, w, suelo)
        ..lineTo(w, h)
        ..lineTo(0, h)
        ..close(),
      p,
    );
    p.color = acento;
    canvas.drawPath(
      Path()
        ..moveTo(0, h * 0.93)
        ..quadraticBezierTo(w * 0.5, h * 0.85, w, h * 0.94)
        ..lineTo(w, h)
        ..lineTo(0, h)
        ..close(),
      p,
    );

    // Edificio.
    final cx = w / 2;
    final ancho = w * 0.36;
    final alto = h * 0.4;
    final base = suelo;
    // Alas.
    p.color = Colors.white;
    canvas.drawRect(
      Rect.fromLTWH(
        cx - ancho / 2 - w * 0.17,
        base - alto * 0.55,
        w * 0.17,
        alto * 0.55,
      ),
      p,
    );
    canvas.drawRect(
      Rect.fromLTWH(cx + ancho / 2, base - alto * 0.55, w * 0.17, alto * 0.55),
      p,
    );
    p.color = verde;
    canvas.drawRect(
      Rect.fromLTWH(cx - ancho / 2 - w * 0.17, base - alto * 0.58, w * 0.17, 3),
      p,
    );
    canvas.drawRect(
      Rect.fromLTWH(cx + ancho / 2, base - alto * 0.58, w * 0.17, 3),
      p,
    );
    p.color = const Color(0xFF3AA6B0);
    for (var i = 0; i < 3; i++) {
      canvas.drawRect(
        Rect.fromLTWH(
          cx - ancho / 2 - w * 0.15 + i * w * 0.05,
          base - alto * 0.4,
          8,
          9,
        ),
        p,
      );
      canvas.drawRect(
        Rect.fromLTWH(
          cx + ancho / 2 + w * 0.02 + i * w * 0.05,
          base - alto * 0.4,
          8,
          9,
        ),
        p,
      );
    }
    // Cuerpo central.
    p.color = Colors.white;
    canvas.drawRect(Rect.fromLTWH(cx - ancho / 2, base - alto, ancho, alto), p);
    // Frontón.
    p.color = verde;
    canvas.drawPath(
      Path()
        ..moveTo(cx - ancho / 2 - 8, base - alto)
        ..lineTo(cx, base - alto - h * 0.17)
        ..lineTo(cx + ancho / 2 + 8, base - alto)
        ..close(),
      p,
    );
    final tp = TextPainter(
      text: const TextSpan(
        text: 'UTH',
        style: TextStyle(
          color: Colors.white,
          fontSize: 11,
          fontWeight: FontWeight.w900,
        ),
      ),
      textDirection: TextDirection.ltr,
    )..layout();
    tp.paint(canvas, Offset(cx - tp.width / 2, base - alto - h * 0.1));
    // Columnas.
    p.color = const Color(0xFFE3ECE7);
    const n = 5;
    final paso = ancho / (n + 1);
    for (var i = 1; i <= n; i++) {
      canvas.drawRect(
        Rect.fromLTWH(
          cx - ancho / 2 + paso * i - 3,
          base - alto + 4,
          6,
          alto - 4,
        ),
        p,
      );
    }
    // Puerta.
    p.color = verde;
    canvas.drawRRect(
      RRect.fromRectAndCorners(
        Rect.fromLTWH(cx - 10, base - alto * 0.45, 20, alto * 0.45),
        topLeft: const Radius.circular(10),
        topRight: const Radius.circular(10),
      ),
      p,
    );
    // Escalones y camino.
    p.color = const Color(0xFFE3ECE7);
    canvas.drawRect(
      Rect.fromLTWH(cx - ancho / 2 - 8, base - 3, ancho + 16, 3),
      p,
    );
    p.color = const Color(0xFFEAF3EE);
    canvas.drawPath(
      Path()
        ..moveTo(cx - 14, base)
        ..lineTo(cx + 14, base)
        ..lineTo(cx + w * 0.16, h)
        ..lineTo(cx - w * 0.16, h)
        ..close(),
      p,
    );

    // Árboles.
    void arbol(double x, double e) {
      p.color = const Color(0xFF6B4A2B);
      canvas.drawRect(
        Rect.fromLTWH(x - 3 * e, suelo - 24 * e, 6 * e, 26 * e),
        p,
      );
      p.color = const Color(0xFF4FAE3F);
      canvas.drawCircle(Offset(x, suelo - 42 * e), 19 * e, p);
      canvas.drawCircle(Offset(x - 14 * e, suelo - 30 * e), 14 * e, p);
      canvas.drawCircle(Offset(x + 14 * e, suelo - 30 * e), 14 * e, p);
      p.color = const Color(0xFF7CC857);
      canvas.drawCircle(Offset(x - 5 * e, suelo - 46 * e), 9 * e, p);
    }

    final e = (h / 170).clamp(0.7, 1.3);
    arbol(w * 0.1, e);
    arbol(w * 0.9, e);
    // Arbustos.
    p.color = const Color(0xFF3E9F4A);
    for (final x in [0.3, 0.7]) {
      canvas.drawCircle(Offset(w * x, suelo - 2), 9 * e, p);
    }
  }

  @override
  bool shouldRepaint(covariant CustomPainter old) => false;
}
