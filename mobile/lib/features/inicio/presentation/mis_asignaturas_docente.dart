import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/router/rutas.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../../shared/widgets/contenido.dart';
import '../domain/modelos_inicio.dart';
import 'providers_inicio.dart';

/// "Mis asignaturas" del Docente.
class MisAsignaturasDocente extends ConsumerWidget {
  const MisAsignaturasDocente({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final asignaturas = ref.watch(asignaturasDocenteProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(Textos.misAsignaturas)),
      body: ListaAsync<List<AsignaturaDocente>>(
        key: const Key('mis_asignaturas_docente'),
        valor: asignaturas,
        onRefrescar: () => ref.refresh(asignaturasDocenteProvider.future),
        onReintentar: () => ref.invalidate(asignaturasDocenteProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: Textos.sinAsignaturasDocente,
        construir: (l) => [for (final a in l) TarjetaAsignaturaDocente(a)],
      ),
    );
  }
}

class TarjetaAsignaturaDocente extends StatelessWidget {
  const TarjetaAsignaturaDocente(this.a, {super.key});
  final AsignaturaDocente a;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Card(
      key: Key('asignatura_${a.id}'),
      child: Semantics(
        container: true,
        button: true,
        label:
            '${a.codigo} ${a.nombre}. Sección ${a.seccion}. '
            'Periodo ${a.periodo}. ${Textos.matriculados}: ${a.estudiantesMatriculados}',
        excludeSemantics: true,
        child: InkWell(
          // Fase 11: abre el detalle (Sesiones · Dashboard · Parámetros).
          onTap: () => context.push('${Rutas.docenteAsignaturas}/${a.id}'),
          child: ConAzulejo(
            icono: Icons.class_rounded,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  a.codigo,
                  style: tema.textTheme.labelLarge?.copyWith(
                    color: tema.colorScheme.primary,
                  ),
                ),
                Text(a.nombre, style: tema.textTheme.titleMedium),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 16,
                  runSpacing: 4,
                  children: [
                    Text('Sección ${a.seccion}'),
                    Text('Periodo ${a.periodo}'),
                    IconoTexto(
                      icono: Icons.people_outline,
                      texto:
                          '${Textos.matriculados}: ${a.estudiantesMatriculados}',
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
