import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../../shared/widgets/contenido.dart';
import '../domain/modelos_inicio.dart';
import 'providers_inicio.dart';

/// "Mis asignaturas" del Estudiante (matrículas Activa y Retirada).
class MisMatriculasEstudiante extends ConsumerWidget {
  const MisMatriculasEstudiante({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final matriculas = ref.watch(matriculasEstudianteProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(Textos.misAsignaturas)),
      body: ListaAsync<List<MatriculaEstudiante>>(
        key: const Key('mis_matriculas_estudiante'),
        valor: matriculas,
        onRefrescar: () => ref.refresh(matriculasEstudianteProvider.future),
        onReintentar: () => ref.invalidate(matriculasEstudianteProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: Textos.sinMatriculas,
        construir: (l) => [for (final m in l) _TarjetaMatricula(m)],
      ),
    );
  }
}

class _TarjetaMatricula extends StatelessWidget {
  const _TarjetaMatricula(this.m);
  final MatriculaEstudiante m;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Card(
      key: Key('matricula_${m.asignaturaId}'),
      child: Semantics(
        container: true,
        label:
            '${m.codigo} ${m.nombre}. Sección ${m.seccion}. '
            'Periodo ${m.periodo}. Matrícula ${m.estado}',
        excludeSemantics: true,
        child: ConAzulejo(
          icono: Icons.menu_book_rounded,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                m.codigo,
                style: tema.textTheme.labelLarge?.copyWith(
                  color: tema.colorScheme.primary,
                ),
              ),
              Text(m.nombre, style: tema.textTheme.titleMedium),
              const SizedBox(height: 8),
              Wrap(
                spacing: 16,
                runSpacing: 4,
                children: [
                  Text('Sección ${m.seccion}'),
                  Text('Periodo ${m.periodo}'),
                  IconoTexto(
                    icono: m.activa
                        ? Icons.check_circle_outline
                        : Icons.remove_circle_outline,
                    texto: m.estado,
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}
