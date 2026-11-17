import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/time/reloj.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../domain/modelos_sesiones.dart';
import 'providers_sesiones.dart';

/// Estado de una sesión: color + ícono + texto (nunca solo color).
class ChipEstadoSesion extends StatelessWidget {
  const ChipEstadoSesion(this.estadoApi, {super.key});
  final String estadoApi;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final e = EstadoSesionClase.fromApi(estadoApi);
    final color =
        e?.color(tema.brightness) ?? tema.colorScheme.onSurfaceVariant;
    final etiqueta = e?.etiqueta ?? estadoApi;
    return Semantics(
      label: 'Estado: $etiqueta',
      excludeSemantics: true,
      child: IconoTexto(
        icono: e?.icono ?? Icons.help_outline,
        texto: etiqueta,
        color: color,
        estilo: TextStyle(color: color, fontWeight: FontWeight.w600),
      ),
    );
  }
}

/// Fila de la lista de sesiones: título, fecha y hora local, duración y estado.
class TarjetaSesion extends ConsumerWidget {
  const TarjetaSesion(this.s, {super.key});
  final SesionClase s;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final tema = Theme.of(context);
    final cuando =
        '${formatearFecha(s.inicioProgramadoUtc)}, '
        '${formatearHora(s.inicioProgramadoUtc)}';
    final estado = EstadoSesionClase.etiquetaDe(s.estadoApi);
    return Card(
      key: Key('sesion_${s.id}'),
      child: Semantics(
        button: true,
        label:
            '${s.titulo}. $cuando. ${s.duracionMinutos} minutos. Estado: $estado',
        excludeSemantics: true,
        child: InkWell(
          onTap: () =>
              context.push('${ref.read(prefijoRolProvider)}/sesiones/${s.id}'),
          child: ConAzulejo(
            icono: Icons.videocam_rounded,
            color: ColorAzulejo.violeta,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.titulo, style: tema.textTheme.titleMedium),
                const SizedBox(height: 4),
                IconoTexto(icono: Icons.event, texto: cuando),
                IconoTexto(
                  icono: Icons.timelapse,
                  texto: '${s.duracionMinutos} min',
                ),
                const SizedBox(height: 4),
                ChipEstadoSesion(s.estadoApi),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
