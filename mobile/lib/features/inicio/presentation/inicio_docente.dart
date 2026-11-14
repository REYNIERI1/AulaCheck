import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/router/rutas.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../../shared/widgets/tarjeta_info.dart';
import '../domain/modelos_inicio.dart';
import 'comunes_inicio.dart';
import 'providers_inicio.dart';

class InicioDocente extends ConsumerWidget {
  const InicioDocente({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final asignaturas = ref.watch(asignaturasDocenteProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(Textos.navInicio)),
      body: ListaAsync<List<AsignaturaDocente>>(
        key: const Key('inicio_docente'),
        valor: asignaturas,
        onRefrescar: () => ref.refresh(asignaturasDocenteProvider.future),
        onReintentar: () => ref.invalidate(asignaturasDocenteProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: Textos.sinAsignaturasDocente,
        encabezado: const [
          Bienvenida(),
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
          TituloSeccion(Textos.misAsignaturas),
        ],
        construir: (l) => [
          TarjetaInfo(
            key: const Key('tarjeta_mis_asignaturas'),
            titulo: Textos.misAsignaturas,
            valor: '${l.length}',
            subtitulo:
                '${Textos.totalMatriculados}: ${l.fold<int>(0, (a, x) => a + x.estudiantesMatriculados)}',
            icono: Icons.class_outlined,
            onTap: () => context.go(Rutas.docenteAsignaturas),
          ),
        ],
      ),
    );
  }
}
