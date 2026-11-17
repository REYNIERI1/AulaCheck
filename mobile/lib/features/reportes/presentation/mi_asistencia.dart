import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../core/config/textos_docente.dart';
import '../../../core/router/rutas.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../../shared/widgets/estados.dart';
import '../../inicio/domain/modelos_inicio.dart';
import '../../inicio/presentation/inicio_estudiante.dart';
import '../../inicio/presentation/providers_inicio.dart';
import 'providers_reportes.dart';
import 'widgets_reportes.dart';

/// Lista paginada de registros del Estudiante (todas o una asignatura).
class _ListaRegistros extends ConsumerWidget {
  const _ListaRegistros({
    super.key,
    required this.asignaturaId,
    required this.encabezado,
    required this.mostrarAsignatura,
    this.alRefrescar,
  });

  final int? asignaturaId;
  final List<Widget> encabezado;
  final bool mostrarAsignatura;
  final VoidCallback? alRefrescar;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final proveedor = misAsistenciasProvider(asignaturaId);
    Future<void> cargarMas() async {
      try {
        await ref.read(proveedor.notifier).cargarMas();
      } catch (e) {
        if (context.mounted) avisarError(context, e);
      }
    }

    return ListaAsync<ListaRegistros>(
      valor: ref.watch(proveedor),
      onRefrescar: () {
        alRefrescar?.call();
        return ref.refresh(proveedor.future);
      },
      onReintentar: () => ref.invalidate(proveedor),
      esVacio: (l) => l.items.isEmpty,
      mensajeVacio: TR.sinRegistros,
      vacio: () => const EstadoVacio(
        mensaje: TR.sinRegistros,
        icono: Icons.fact_check_rounded,
        ayuda: Textos.ayudaSinAsistencia,
      ),
      encabezado: encabezado,
      construir: (l) => [
        for (final r in l.items)
          TarjetaRegistro(r, mostrarAsignatura: mostrarAsignatura),
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Text(
            TR.mostrando(l.items.length, l.total),
            key: const Key('registros_conteo'),
            textAlign: TextAlign.center,
          ),
        ),
        if (l.hayMas)
          BotonAccion(
            key: const Key('registros_cargar_mas'),
            texto: TR.cargarMas,
            icono: Icons.expand_more,
            onPressed: l.cargandoMas ? null : cargarMas,
          ),
      ],
    );
  }
}

/// Pestaña "Asistencia" del Estudiante: todos sus registros, con filtro por
/// asignatura.
class MiAsistenciaScreen extends ConsumerWidget {
  const MiAsistenciaScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final filtro = ref.watch(filtroMiAsistenciaProvider);
    final asignaturas =
        ref.watch(resumenAsistenciaProvider).value ??
        const <ResumenAsistenciaAsignatura>[];
    void elegir(int? id) =>
        ref.read(filtroMiAsistenciaProvider.notifier).elegir(id);

    return Scaffold(
      appBar: AppBar(title: const Text(TR.miAsistencia)),
      body: _ListaRegistros(
        key: const Key('mi_asistencia'),
        asignaturaId: filtro,
        mostrarAsignatura: true,
        alRefrescar: () => ref.invalidate(resumenAsistenciaProvider),
        encabezado: [
          const Align(
            alignment: Alignment.centerLeft,
            child: DistintivoSimulado(),
          ),
          Wrap(
            spacing: 8,
            runSpacing: 4,
            children: [
              ChoiceChip(
                key: const Key('filtro_asignatura_todas'),
                label: const Text(TR.todas),
                selected: filtro == null,
                onSelected: (_) => elegir(null),
              ),
              for (final a in asignaturas)
                ChoiceChip(
                  key: Key('filtro_asignatura_${a.asignaturaId}'),
                  label: Text(a.codigo),
                  tooltip: a.nombre,
                  selected: filtro == a.asignaturaId,
                  onSelected: (_) => elegir(a.asignaturaId),
                ),
            ],
          ),
          const SizedBox(height: 8),
        ],
      ),
    );
  }
}

/// Detalle de una asignatura del Estudiante: indicadores y registros.
class DetalleAsistenciaAsignaturaScreen extends ConsumerWidget {
  const DetalleAsistenciaAsignaturaScreen({
    super.key,
    required this.asignaturaId,
  });
  final int asignaturaId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final resumen = ref.watch(resumenAsistenciaProvider);
    final r = resumen.value
        ?.where((x) => x.asignaturaId == asignaturaId)
        .firstOrNull;
    return Scaffold(
      key: const Key('detalle_mi_asistencia'),
      appBar: AppBar(
        leading: const BotonVolver(respaldo: Rutas.estudiante),
        title: Text(r == null ? TR.miAsistencia : '${r.codigo} · ${r.nombre}'),
      ),
      body: _ListaRegistros(
        key: const Key('detalle_mi_asistencia_lista'),
        asignaturaId: asignaturaId,
        mostrarAsignatura: false,
        alRefrescar: () => ref.invalidate(resumenAsistenciaProvider),
        encabezado: [
          SeccionAsync<List<ResumenAsistenciaAsignatura>>(
            nombre: 'indicadores',
            valor: resumen,
            onReintentar: () => ref.invalidate(resumenAsistenciaProvider),
            construir: (_) => r == null
                ? const Padding(
                    padding: EdgeInsets.all(16),
                    child: Text(
                      TR.asignaturaNoEncontrada,
                      key: Key('asignatura_no_encontrada'),
                    ),
                  )
                : TarjetaResumenAsistencia(
                    r,
                    key: const Key('detalle_indicadores'),
                    conClave: false,
                  ),
          ),
          const SizedBox(height: 8),
        ],
      ),
    );
  }
}
