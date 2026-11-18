import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';
import '../../../core/router/rutas.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/componentes_hero.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/estados.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../dashboard/data/dashboard_repository.dart';
import '../../sesiones/domain/modelos_sesiones.dart';
import '../domain/modelos_inicio.dart';
import 'providers_inicio.dart';

class InicioDocente extends ConsumerWidget {
  const InicioDocente({super.key});

  String _ruta(int asignaturaId) => '${Rutas.docenteAsignaturas}/$asignaturaId';

  /// "+ Crear sesión": abre la asignatura (con un selector si hay varias).
  Future<void> _crearSesion(
    BuildContext context,
    List<AsignaturaDocente> l,
  ) async {
    if (l.length == 1) {
      context.push(_ruta(l.first.id));
      return;
    }
    final id = await showModalBottomSheet<int>(
      context: context,
      showDragHandle: true,
      isScrollControlled: true,
      builder: (ctx) => SafeArea(
        child: SingleChildScrollView(
          key: const Key('selector_asignatura'),
          padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                Textos.elegirAsignatura,
                style: Theme.of(ctx).textTheme.titleMedium,
              ),
              const SizedBox(height: 8),
              for (final a in l)
                FilaLista(
                  key: Key('elegir_asignatura_${a.id}'),
                  titulo: a.nombre,
                  subtitulo: '${a.codigo} · Sección ${a.seccion}',
                  icono: Icons.class_rounded,
                  onTap: () => Navigator.of(ctx).pop(a.id),
                ),
            ],
          ),
        ),
      ),
    );
    if (id != null && context.mounted) context.push(_ruta(id));
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final asignaturas = ref.watch(asignaturasDocenteProvider);
    return PaginaConCabecera(
      cuerpo: ListaAsync<List<AsignaturaDocente>>(
        key: const Key('inicio_docente'),
        valor: asignaturas,
        onRefrescar: () {
          ref.invalidate(sesionesRecientesProvider);
          return ref.refresh(asignaturasDocenteProvider.future);
        },
        onReintentar: () => ref.invalidate(asignaturasDocenteProvider),
        esVacio: (l) => l.isEmpty,
        mensajeVacio: Textos.sinAsignaturasDocente,
        encabezado: const [
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
          SizedBox(height: 8),
        ],
        construir: (l) => [
          TarjetaHero(
            key: const Key('tarjeta_mis_asignaturas'),
            etiqueta: Textos.misAsignaturas,
            cifra: '${l.length}',
            subtitulo:
                '${l.length == 1 ? 'asignatura' : 'asignaturas'} · '
                '${l.fold<int>(0, (a, x) => a + x.estudiantesMatriculados)} estudiantes',
            icono: Icons.class_rounded,
            accion: BotonHero(
              key: const Key('inicio_crear_sesion'),
              texto: Textos.crearSesion,
              icono: Icons.add_rounded,
              onPressed: () => _crearSesion(context, l),
            ),
          ),
          const TituloBloque(Textos.misAsignaturas),
          for (final a in l)
            FilaLista(
              key: Key('inicio_asignatura_${a.id}'),
              titulo: a.nombre,
              subtitulo:
                  'Sección ${a.seccion} · ${a.estudiantesMatriculados} estudiantes',
              icono: Icons.menu_book_rounded,
              onTap: () => context.push(_ruta(a.id)),
            ),
          _SesionesRecientes(l, () => _crearSesion(context, l)),
        ],
      ),
    );
  }
}

/// Sesiones recientes con el porcentaje real del reporte de su asignatura
/// (solo si la sesión está procesada; si no, su estado en un chip neutro).
class _SesionesRecientes extends ConsumerWidget {
  const _SesionesRecientes(this.asignaturas, this.alCrear);
  final List<AsignaturaDocente> asignaturas;
  final VoidCallback alCrear;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    // Sin datos (cargando o error) la sección no se muestra: no es crítica.
    final sesiones = ref.watch(sesionesRecientesProvider).value;
    if (sesiones == null) return const SizedBox.shrink();
    if (sesiones.isEmpty) {
      return Column(
        key: const Key('sesiones_recientes'),
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const TituloBloque(Textos.sesionesRecientes),
          Card(
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: EstadoVacio(
                key: const Key('reciente_vacio'),
                compacto: true,
                icono: Icons.event_note_rounded,
                mensaje: Textos.sinSesionesRecientes,
                titulo: Textos.aunNoHaySesiones,
                etiquetaAccion: Textos.crearSesion,
                claveAccion: const Key('reciente_crear_sesion'),
                onAccion: alCrear,
              ),
            ),
          ),
        ],
      );
    }
    return Column(
      key: const Key('sesiones_recientes'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const TituloBloque(Textos.sesionesRecientes),
        for (final s in sesiones) _FilaSesion(s),
      ],
    );
  }
}

class _FilaSesion extends ConsumerWidget {
  const _FilaSesion(this.s);
  final SesionClase s;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final e = s.estado;
    double? pct;
    if (e == EstadoSesionClase.procesada) {
      final rep = ref.watch(reporteAsignaturaProvider(s.asignaturaId)).value;
      pct = rep?.sesiones
          .where((x) => x.sesionId == s.id)
          .firstOrNull
          ?.porcentajeAsistencia;
    }
    return FilaLista(
      key: Key('reciente_${s.id}'),
      titulo: s.titulo,
      subtitulo:
          '${s.asignaturaCodigo} · ${formatearFecha(s.inicioProgramadoUtc)}',
      icono: Icons.videocam_rounded,
      trailing: pct != null
          ? ChipPorcentaje(formatearPorcentaje(pct), porcentaje: pct)
          : _ChipEstado(s.estadoApi),
      onTap: () => context.push('${Rutas.docente}/sesiones/${s.id}'),
    );
  }
}

/// Chip de estado con color: En curso verde marca, Finalizada verde, Programada gris,
/// Cancelada rojo suave.
class _ChipEstado extends StatelessWidget {
  const _ChipEstado(this.estadoApi);
  final String estadoApi;

  @override
  Widget build(BuildContext context) {
    final etiqueta = EstadoSesionClase.etiquetaDe(estadoApi);
    final c = switch (EstadoSesionClase.fromApi(estadoApi)) {
      EstadoSesionClase.enCurso => Paleta.marca,
      EstadoSesionClase.finalizada => Paleta.verde,
      EstadoSesionClase.cancelada => Paleta.rojo,
      _ => null,
    };
    if (c == null) return ChipNeutro(etiqueta);
    final oscuro = Theme.of(context).brightness == Brightness.dark;
    final fg = oscuro ? Color.lerp(c, Colors.white, 0.45)! : c;
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: c.withValues(alpha: oscuro ? 0.22 : 0.12),
        borderRadius: BorderRadius.circular(20),
      ),
      child: Text(
        etiqueta,
        style: TextStyle(color: fg, fontWeight: FontWeight.w700, fontSize: 12),
      ),
    );
  }
}
