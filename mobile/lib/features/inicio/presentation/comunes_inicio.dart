import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../auth/presentation/sesion_controller.dart';

/// Saludo con el nombre del usuario de la sesión.
class Bienvenida extends ConsumerWidget {
  const Bienvenida({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final u = ref.watch(usuarioActualProvider);
    if (u == null) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: Text(
        Textos.bienvenida(u.nombreCompleto),
        style: Theme.of(context).textTheme.titleLarge,
      ),
    );
  }
}

/// Título de sección accesible.
class TituloSeccion extends StatelessWidget {
  const TituloSeccion(this.texto, {super.key});
  final String texto;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(top: 16, bottom: 8),
      child: Semantics(
        header: true,
        child: Text(texto, style: Theme.of(context).textTheme.titleMedium),
      ),
    );
  }
}

/// Conteo de un estado de asistencia: ícono + etiqueta + número (nunca solo color).
class ConteoEstado extends StatelessWidget {
  const ConteoEstado({super.key, required this.estado, required this.cantidad});
  final EstadoAsistencia estado;
  final int cantidad;

  @override
  Widget build(BuildContext context) {
    final color = estado.colorEn(context);
    return Semantics(
      label: '${estado.etiqueta}: $cantidad',
      excludeSemantics: true,
      child: IconoTexto(
        icono: estado.icono,
        texto: '${estado.etiqueta}: $cantidad',
        color: color,
        estilo: TextStyle(color: color, fontWeight: FontWeight.w600),
      ),
    );
  }
}
