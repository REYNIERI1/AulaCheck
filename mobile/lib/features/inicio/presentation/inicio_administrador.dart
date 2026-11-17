import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/router/rutas.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/componentes_hero.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../domain/modelos_inicio.dart';
import 'providers_inicio.dart';

/// Texto de una ejecución de sincronización (para tarjetas y detalle).
String describirSincronizacion(SincronizacionCanvas s) {
  final cuando = s.inicioUtc == null
      ? ''
      : ' · ${formatearFechaHora(s.inicioUtc!)}';
  return '${s.resultado} · ${s.periodo}$cuando';
}

class InicioAdministrador extends ConsumerWidget {
  const InicioAdministrador({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final conteos = ref.watch(conteosAdminProvider);
    final sync = ref.watch(ultimaSincronizacionProvider);
    // "Sesiones hoy" es independiente: si falla, la tarjeta muestra "—".
    final hoy = ref.watch(sesionesHoyProvider);

    final subtituloSync = sync.isLoading
        ? Textos.cargando
        : sync.hasError
        ? mensajeDe(sync.error!)
        : (sync.value == null
              ? Textos.sinSincronizaciones
              : '${Textos.ultimaEjecucion}: ${describirSincronizacion(sync.value!)}');

    return PaginaConCabecera(
      cuerpo: ListaAsync<ConteosAdmin>(
        key: const Key('inicio_administrador'),
        valor: conteos,
        onRefrescar: () {
          ref.invalidate(ultimaSincronizacionProvider);
          ref.invalidate(sesionesHoyProvider);
          return ref.refresh(conteosAdminProvider.future);
        },
        onReintentar: () {
          ref.invalidate(conteosAdminProvider);
          ref.invalidate(ultimaSincronizacionProvider);
          ref.invalidate(sesionesHoyProvider);
        },
        esVacio: (_) => false,
        mensajeVacio: '',
        encabezado: const [
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
          SizedBox(height: 8),
        ],
        construir: (c) => [
          TarjetaHero(
            key: const Key('tarjeta_sesiones_hoy'),
            etiqueta: Textos.sesionesHoy,
            cifra: hoy.hasValue ? '${hoy.value}' : '—',
            subtitulo:
                '${c.asignaturas} asignaturas · ${c.estudiantes} estudiantes',
            icono: Icons.event_available_rounded,
          ),
          const SizedBox(height: 8),
          _FilaIndicadores(
            hijos: [
              TarjetaIndicador(
                compacta: true,
                key: const Key('tarjeta_asignaturas'),
                etiqueta: Textos.asignaturas,
                valor: '${c.asignaturas}',
                icono: Icons.class_rounded,
                // Fase 11: el Administrador reutiliza las pantallas del Docente.
                onTap: () => context.push(Rutas.adminAsignaturas),
              ),
              TarjetaIndicador(
                compacta: true,
                key: const Key('tarjeta_estudiantes'),
                etiqueta: Textos.estudiantes,
                valor: '${c.estudiantes}',
                icono: Icons.school_rounded,
              ),
              TarjetaIndicador(
                compacta: true,
                key: const Key('tarjeta_usuarios'),
                etiqueta: Textos.usuarios,
                valor: '${c.usuarios}',
                icono: Icons.group_rounded,
              ),
            ],
          ),
          FilaLista(
            key: const Key('tarjeta_canvas'),
            titulo: Textos.sincronizacionCanvas,
            subtitulo: subtituloSync,
            icono: Icons.sync_alt_rounded,
            onTap: () => context.go(Rutas.adminCanvas),
          ),
          const TituloBloque(Textos.accesosRapidos),
          RejillaDos(
            hijos: [
              TarjetaAcceso(
                key: const Key('acceso_asignaturas'),
                etiqueta: Textos.asignaturas,
                icono: Icons.class_rounded,
                onTap: () => context.push(Rutas.adminAsignaturas),
              ),
              TarjetaAcceso(
                key: const Key('acceso_canvas'),
                etiqueta: Textos.navCanvas,
                icono: Icons.sync_alt_rounded,
                onTap: () => context.go(Rutas.adminCanvas),
              ),
            ],
          ),
          const Padding(
            padding: EdgeInsets.only(top: 8),
            child: Text(Textos.gestionPendiente),
          ),
        ],
      ),
    );
  }
}

/// Tres tarjetas compactas en una fila (con texto muy grande, 2 + 1 columnas).
class _FilaIndicadores extends StatelessWidget {
  const _FilaIndicadores({required this.hijos});
  final List<Widget> hijos;

  @override
  Widget build(BuildContext context) {
    if (MediaQuery.textScalerOf(context).scale(1) > 1.3) {
      return RejillaDos(hijos: hijos);
    }
    return IntrinsicHeight(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          for (var i = 0; i < hijos.length; i++) ...[
            if (i > 0) const SizedBox(width: 8),
            Expanded(child: hijos[i]),
          ],
        ],
      ),
    );
  }
}
