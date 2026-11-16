import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/router/rutas.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../../shared/widgets/tarjeta_info.dart';
import '../domain/modelos_inicio.dart';
import 'comunes_inicio.dart';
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

    final subtituloSync = sync.isLoading
        ? Textos.cargando
        : sync.hasError
        ? mensajeDe(sync.error!)
        : (sync.value == null
              ? Textos.sinSincronizaciones
              : '${Textos.ultimaEjecucion}: ${describirSincronizacion(sync.value!)}');

    return Scaffold(
      appBar: AppBar(title: const Text(Textos.navInicio)),
      body: ListaAsync<ConteosAdmin>(
        key: const Key('inicio_administrador'),
        valor: conteos,
        onRefrescar: () {
          ref.invalidate(ultimaSincronizacionProvider);
          return ref.refresh(conteosAdminProvider.future);
        },
        onReintentar: () {
          ref.invalidate(conteosAdminProvider);
          ref.invalidate(ultimaSincronizacionProvider);
        },
        esVacio: (_) => false,
        mensajeVacio: '',
        encabezado: const [
          Bienvenida(),
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
        ],
        construir: (c) => [
          TarjetaInfo(
            key: const Key('tarjeta_asignaturas'),
            titulo: Textos.asignaturas,
            valor: '${c.asignaturas}',
            icono: Icons.class_outlined,
            // Fase 11: el Administrador reutiliza las pantallas del Docente.
            onTap: () => context.push(Rutas.adminAsignaturas),
          ),
          TarjetaInfo(
            key: const Key('tarjeta_estudiantes'),
            titulo: Textos.estudiantes,
            valor: '${c.estudiantes}',
            icono: Icons.school_outlined,
          ),
          TarjetaInfo(
            key: const Key('tarjeta_usuarios'),
            titulo: Textos.usuarios,
            valor: '${c.usuarios}',
            icono: Icons.group_outlined,
          ),
          TarjetaInfo(
            key: const Key('tarjeta_canvas'),
            titulo: Textos.sincronizacionCanvas,
            subtitulo: subtituloSync,
            icono: Icons.sync,
            onTap: () => context.go(Rutas.adminCanvas),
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
