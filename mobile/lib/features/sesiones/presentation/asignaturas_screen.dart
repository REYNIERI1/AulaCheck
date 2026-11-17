import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/config/textos_docente.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../domain/modelos_sesiones.dart';
import 'providers_sesiones.dart';

/// Todas las asignaturas (Administrador). Reutiliza el detalle del Docente.
class AsignaturasScreen extends ConsumerWidget {
  const AsignaturasScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final prefijo = ref.watch(prefijoRolProvider);
    return Scaffold(
      appBar: AppBar(
        leading: BotonVolver(respaldo: prefijo),
        title: const Text(TD.asignaturas),
      ),
      body: ListaAsync<List<Asignatura>>(
        key: const Key('asignaturas_admin'),
        valor: ref.watch(asignaturasProvider),
        onRefrescar: () => ref.refresh(asignaturasProvider.future),
        onReintentar: () => ref.invalidate(asignaturasProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: TD.sinAsignaturas,
        construir: (l) => [for (final a in l) _TarjetaAsignatura(a, prefijo)],
      ),
    );
  }
}

class _TarjetaAsignatura extends StatelessWidget {
  const _TarjetaAsignatura(this.a, this.prefijo);
  final Asignatura a;
  final String prefijo;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Card(
      key: Key('asignatura_${a.id}'),
      child: Semantics(
        button: true,
        label:
            '${a.codigo} ${a.nombre}. Sección ${a.seccion}. Periodo ${a.periodo}. '
            '${Textos.matriculados}: ${a.estudiantesMatriculados}'
            '${a.activa ? '' : '. ${TD.inactiva}'}',
        excludeSemantics: true,
        child: InkWell(
          onTap: () => context.push('$prefijo/asignaturas/${a.id}'),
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
                    if (a.docenteNombre != null)
                      IconoTexto(
                        icono: Icons.person_outline,
                        texto: a.docenteNombre!,
                      ),
                    IconoTexto(
                      icono: Icons.people_outline,
                      texto:
                          '${Textos.matriculados}: ${a.estudiantesMatriculados}',
                    ),
                    if (!a.activa)
                      IconoTexto(
                        icono: Icons.block,
                        texto: TD.inactiva,
                        color: tema.colorScheme.error,
                        estilo: TextStyle(color: tema.colorScheme.error),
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
