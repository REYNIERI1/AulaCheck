import 'dart:math' as math;

import 'package:flutter/material.dart';

/// Paleta exclusiva de la pantalla de login (verde UTH).
class PaletaLogin {
  static const verde = Color(0xFF0B7A3B);
  static const acento = Color(0xFF1FA463);
  static const suave = Color(0xFFE8F6EE);
  static const dorado = Color(0xFFE2B33C);
  static const tinta = Color(0xFF0B1F14);
}

/// Fondo claro con ondas verdes en la esquina superior (dibujado en código).
class FondoOndasLogin extends StatelessWidget {
  const FondoOndasLogin({super.key});

  @override
  Widget build(BuildContext context) =>
      CustomPaint(painter: _PintorOndas(), size: Size.infinite);
}

class _PintorOndas extends CustomPainter {
  @override
  void paint(Canvas canvas, Size s) {
    final w = s.width;
    canvas.drawRect(
      Offset.zero & s,
      Paint()
        ..shader = const LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [Color(0xFFF3FAF6), Color(0xFFFFFFFF)],
        ).createShader(Offset.zero & s),
    );
    final clara = Path()
      ..moveTo(0, 0)
      ..lineTo(w * 0.62, 0)
      ..cubicTo(w * 0.42, w * 0.1, w * 0.18, w * 0.1, 0, w * 0.28)
      ..close();
    canvas.drawPath(
      clara,
      Paint()..color = PaletaLogin.acento.withValues(alpha: 0.35),
    );
    final fuerte = Path()
      ..moveTo(0, 0)
      ..lineTo(w * 0.42, 0)
      ..cubicTo(w * 0.28, w * 0.05, w * 0.1, w * 0.07, 0, w * 0.17)
      ..close();
    canvas.drawPath(
      fuerte,
      Paint()
        ..shader = const LinearGradient(
          colors: [PaletaLogin.verde, PaletaLogin.acento],
        ).createShader(Rect.fromLTWH(0, 0, w * 0.5, w * 0.2)),
    );
  }

  @override
  bool shouldRepaint(covariant CustomPainter old) => false;
}

/// Cabecera: logotipo UTH, línea vertical y marca CYBERFORCE.
class CabeceraMarcas extends StatelessWidget {
  const CabeceraMarcas({super.key});

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: Row(
        mainAxisAlignment: MainAxisAlignment.center,
        crossAxisAlignment: CrossAxisAlignment.center,
        children: [
          const Flexible(child: _LogoUth()),
          Container(
            width: 1,
            height: 56,
            margin: const EdgeInsets.symmetric(horizontal: 12),
            color: Colors.black12,
          ),
          const Flexible(child: _LogoCyberforce()),
        ],
      ),
    );
  }
}

class _LogoUth extends StatelessWidget {
  const _LogoUth();

  @override
  Widget build(BuildContext context) {
    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        SizedBox(
          width: 110,
          height: 46,
          child: CustomPaint(
            painter: _PintorLaurel(),
            child: const Center(
              child: Text(
                'UTH',
                style: TextStyle(
                  fontSize: 30,
                  height: 1,
                  fontWeight: FontWeight.w900,
                  color: Color(0xFF0A5A2C),
                ),
              ),
            ),
          ),
        ),
        const SizedBox(height: 4),
        const FittedBox(
          fit: BoxFit.scaleDown,
          child: Text(
            'Universidad Tecnológica\nde Honduras',
            textAlign: TextAlign.center,
            style: TextStyle(
              fontSize: 11,
              height: 1.15,
              fontWeight: FontWeight.w600,
              color: Color(0xFF0A5A2C),
            ),
          ),
        ),
      ],
    );
  }
}

class _PintorLaurel extends CustomPainter {
  @override
  void paint(Canvas canvas, Size s) {
    final p = Paint()..color = PaletaLogin.dorado;
    final c = Offset(s.width / 2, s.height / 2);
    final rx = s.width / 2 - 4;
    final ry = s.height / 2 - 2;
    for (final lado in [-1, 1]) {
      for (var i = 0; i < 9; i++) {
        final ang = -math.pi / 2 + (i / 8) * math.pi;
        final px = c.dx + lado * rx * math.cos(ang) * 0.98;
        final py = c.dy + ry * math.sin(ang);
        canvas.save();
        canvas.translate(px, py);
        canvas.rotate(lado * (ang + math.pi / 2) + (lado > 0 ? 0.3 : -0.3));
        canvas.drawOval(
          Rect.fromCenter(center: Offset.zero, width: 5, height: 9),
          p,
        );
        canvas.restore();
      }
    }
    // Lazo inferior.
    canvas.drawLine(
      Offset(c.dx - rx * 0.55, s.height - 3),
      Offset(c.dx + rx * 0.55, s.height - 3),
      Paint()
        ..color = PaletaLogin.dorado
        ..strokeWidth = 1.5,
    );
  }

  @override
  bool shouldRepaint(covariant CustomPainter old) => false;
}

class _LogoCyberforce extends StatelessWidget {
  const _LogoCyberforce();

  @override
  Widget build(BuildContext context) {
    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        SizedBox(
          width: 118,
          height: 52,
          child: CustomPaint(painter: _PintorEscudo()),
        ),
        const SizedBox(height: 2),
        const FittedBox(
          fit: BoxFit.scaleDown,
          child: Text(
            'CYBERFORCE',
            style: TextStyle(
              fontSize: 19,
              height: 1,
              fontStyle: FontStyle.italic,
              fontWeight: FontWeight.w900,
              letterSpacing: 0.3,
              color: PaletaLogin.verde,
            ),
          ),
        ),
      ],
    );
  }
}

class _PintorEscudo extends CustomPainter {
  @override
  void paint(Canvas canvas, Size s) {
    final cx = s.width * 0.42;
    const w = 34.0;
    final h = s.height;
    Path escudo(double inset) {
      final x0 = cx - w / 2 + inset;
      final x1 = cx + w / 2 - inset;
      return Path()
        ..moveTo(x0, 4 + inset)
        ..lineTo(cx, 0 + inset)
        ..lineTo(x1, 4 + inset)
        ..lineTo(x1, h * 0.5)
        ..quadraticBezierTo(x1, h * 0.85, cx, h - inset)
        ..quadraticBezierTo(x0, h * 0.85, x0, h * 0.5)
        ..close();
    }

    canvas.drawPath(escudo(0), Paint()..color = PaletaLogin.verde);
    canvas.drawPath(escudo(3), Paint()..color = Colors.white);
    canvas.drawPath(escudo(5), Paint()..color = PaletaLogin.acento);
    // Circuito.
    final l = Paint()
      ..color = Colors.white
      ..strokeWidth = 1.6
      ..style = PaintingStyle.stroke
      ..strokeCap = StrokeCap.round;
    canvas.drawLine(Offset(cx, h * 0.2), Offset(cx, h * 0.8), l);
    canvas.drawLine(Offset(cx, h * 0.45), Offset(cx - 8, h * 0.45), l);
    canvas.drawLine(Offset(cx, h * 0.6), Offset(cx + 8, h * 0.6), l);
    final n = Paint()..color = Colors.white;
    for (final o in [
      Offset(cx - 8, h * 0.45),
      Offset(cx + 8, h * 0.6),
      Offset(cx, h * 0.2),
      Offset(cx - 5, h * 0.33),
      Offset(cx + 5, h * 0.33),
    ]) {
      canvas.drawCircle(o, 2.2, n);
    }
    canvas.drawLine(Offset(cx, h * 0.28), Offset(cx - 5, h * 0.33), l);
    canvas.drawLine(Offset(cx, h * 0.28), Offset(cx + 5, h * 0.33), l);
    // Estela.
    final est = Path()
      ..moveTo(cx + 10, h * 0.62)
      ..quadraticBezierTo(cx + 40, h * 0.5, s.width, h * 0.7)
      ..quadraticBezierTo(cx + 40, h * 0.62, cx + 10, h * 0.8)
      ..close();
    canvas.drawPath(
      est,
      Paint()
        ..shader = const LinearGradient(
          colors: [PaletaLogin.acento, PaletaLogin.verde],
        ).createShader(Rect.fromLTWH(cx, 0, s.width - cx, h)),
    );
  }

  @override
  bool shouldRepaint(covariant CustomPainter old) => false;
}

/// Icono de birrete sobre cuadro verde claro redondeado.
class LogoBirrete extends StatelessWidget {
  const LogoBirrete({super.key});

  @override
  Widget build(BuildContext context) {
    return ExcludeSemantics(
      child: Container(
        width: 76,
        height: 76,
        decoration: BoxDecoration(
          color: const Color(0xFFD9F1E3),
          borderRadius: BorderRadius.circular(22),
        ),
        child: CustomPaint(painter: _PintorBirrete()),
      ),
    );
  }
}

class _PintorBirrete extends CustomPainter {
  @override
  void paint(Canvas canvas, Size s) {
    final w = s.width;
    final h = s.height;
    final claro = Paint()..color = PaletaLogin.acento;
    final oscuro = Paint()..color = PaletaLogin.verde;
    // Base (copa).
    final copa = Path()
      ..moveTo(w * 0.3, h * 0.5)
      ..lineTo(w * 0.3, h * 0.64)
      ..quadraticBezierTo(w * 0.5, h * 0.78, w * 0.7, h * 0.64)
      ..lineTo(w * 0.7, h * 0.5)
      ..lineTo(w * 0.5, h * 0.6)
      ..close();
    canvas.drawPath(copa, oscuro);
    // Tablero.
    final tablero = Path()
      ..moveTo(w * 0.5, h * 0.25)
      ..lineTo(w * 0.84, h * 0.43)
      ..lineTo(w * 0.5, h * 0.62)
      ..lineTo(w * 0.16, h * 0.43)
      ..close();
    canvas.drawPath(tablero, oscuro);
    final cara = Path()
      ..moveTo(w * 0.5, h * 0.3)
      ..lineTo(w * 0.74, h * 0.43)
      ..lineTo(w * 0.5, h * 0.56)
      ..lineTo(w * 0.26, h * 0.43)
      ..close();
    canvas.drawPath(cara, claro);
    canvas.drawCircle(
      Offset(w * 0.5, h * 0.43),
      2,
      Paint()..color = Colors.white,
    );
    // Borla.
    canvas.drawRRect(
      RRect.fromRectAndRadius(
        Rect.fromLTWH(w * 0.81, h * 0.45, 3, h * 0.22),
        const Radius.circular(1.5),
      ),
      oscuro,
    );
  }

  @override
  bool shouldRepaint(covariant CustomPainter old) => false;
}
