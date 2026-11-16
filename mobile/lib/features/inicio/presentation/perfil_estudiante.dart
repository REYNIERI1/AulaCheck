import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../domain/modelos_inicio.dart';
import 'comunes_inicio.dart';
import 'providers_inicio.dart';

/// Resumen global calculado en el cliente a partir del resumen por asignatura.
class ResumenGlobal {
  const ResumenGlobal({required this.sesiones, required this.asistidas});

  factory ResumenGlobal.de(List<ResumenAsistenciaAsignatura> l) =>
      ResumenGlobal(
        sesiones: l.fold(0, (a, r) => a + r.sesiones),
        asistidas: l.fold(0, (a, r) => a + r.presentes + r.tardes),
      );

  final int sesiones;

  /// Presentes + tardes.
  final int asistidas;

  /// % global = (presentes + tardes) / sesiones × 100; `null` si no hay sesiones.
  double? get porcentaje => sesiones == 0 ? null : asistidas * 100 / sesiones;

  String get porcentajeTexto =>
      porcentaje == null ? TR.sinDato : formatearPorcentaje(porcentaje!);
}

/// Perfil ampliado del Estudiante (Fase 12): resumen global y matrículas.
class PerfilEstudianteExtra extends ConsumerWidget {
  const PerfilEstudianteExtra({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return Column(
      key: const Key('perfil_estudiante'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const TituloSeccion(TR.resumenGlobal),
        SeccionAsync<List<ResumenAsistenciaAsignatura>>(
          nombre: 'perfil_global',
          valor: ref.watch(resumenAsistenciaProvider),
          onReintentar: () => ref.invalidate(resumenAsistenciaProvider),
          construir: (l) {
            final g = ResumenGlobal.de(l);
            return Card(
              key: const Key('perfil_global'),
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    DatoEtiquetado(
                      TR.totalSesiones,
                      '${g.sesiones}',
                      key: const Key('perfil_global_sesiones'),
                    ),
                    DatoEtiquetado(
                      TR.porcentajeGlobal,
                      g.porcentajeTexto,
                      key: const Key('perfil_global_porcentaje'),
                    ),
                  ],
                ),
              ),
            );
          },
        ),
        const TituloSeccion(TR.misAsignaturas),
        SeccionAsync<List<MatriculaEstudiante>>(
          nombre: 'perfil_matriculas',
          valor: ref.watch(matriculasEstudianteProvider),
          onReintentar: () => ref.invalidate(matriculasEstudianteProvider),
          esVacio: (l) => l.isEmpty,
          mensajeVacio: TR.sinMatriculas,
          construir: (l) => Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  for (final m in l)
                    Padding(
                      key: Key('perfil_matricula_${m.asignaturaId}'),
                      padding: const EdgeInsets.symmetric(vertical: 4),
                      child: IconoTexto(
                        icono: m.activa
                            ? Icons.check_circle_outline
                            : Icons.remove_circle_outline,
                        texto:
                            '${m.codigo} · ${m.nombre} · Sección ${m.seccion} · '
                            '${m.periodo} · ${m.estado}',
                      ),
                    ),
                ],
              ),
            ),
          ),
        ),
      ],
    );
  }
}
