import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/error_app.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/componentes_hero.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/estados.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../../sesiones/presentation/campos_formulario.dart';
import '../../sesiones/presentation/providers_sesiones.dart';
import '../data/reportes_repository.dart';
import '../domain/modelos_reportes.dart';
import 'providers_reportes.dart';
import 'widgets_reportes.dart';

/// Pestaña "Reportes" del detalle de asignatura: filtro de rango, totales,
/// estudiantes (tabla o tarjetas), "Solo en riesgo" y exportación CSV.
class ReportesTab extends ConsumerStatefulWidget {
  const ReportesTab({
    super.key,
    required this.asignaturaId,
    this.alVerSesiones,
  });
  final int asignaturaId;

  /// Cambia a la pestaña Sesiones (botón del estado vacío).
  final VoidCallback? alVerSesiones;

  @override
  ConsumerState<ReportesTab> createState() => _ReportesTabState();
}

class _ReportesTabState extends ConsumerState<ReportesTab> {
  final _form = GlobalKey<FormState>();
  final _desde = TextEditingController();
  final _hasta = TextEditingController();
  bool _soloRiesgo = false;
  String? _errorRango;

  int get _id => widget.asignaturaId;

  @override
  void initState() {
    super.initState();
    final r = ref.read(rangoReporteProvider(_id));
    if (r.desde != null) _desde.text = textoFecha(r.desde!);
    if (r.hasta != null) _hasta.text = textoFecha(r.hasta!);
  }

  @override
  void dispose() {
    _desde.dispose();
    _hasta.dispose();
    super.dispose();
  }

  void _aplicar() {
    setState(() => _errorRango = null);
    if (!(_form.currentState?.validate() ?? false)) return;
    final d = parsearFecha(_desde.text);
    final h = parsearFecha(_hasta.text);
    if (d != null && h != null) {
      if (h.isBefore(d)) {
        setState(() => _errorRango = TR.vRango);
        return;
      }
      if (h.difference(d).inDays + 1 > 366) {
        setState(() => _errorRango = TR.vRangoMaximo);
        return;
      }
    }
    FocusScope.of(context).unfocus();
    ref
        .read(rangoReporteProvider(_id).notifier)
        .aplicar(RangoFechas(desde: d, hasta: h));
  }

  void _limpiar() {
    _desde.clear();
    _hasta.clear();
    setState(() => _errorRango = null);
    ref.read(rangoReporteProvider(_id).notifier).aplicar(RangoFechas.vacio);
  }

  void _abrir(IndicadoresEstudiante e) => context.push(
    '${ref.read(prefijoRolProvider)}/asignaturas/$_id/estudiantes/${e.estudianteId}',
  );

  @override
  Widget build(BuildContext context) {
    final rango = ref.watch(rangoReporteProvider(_id));
    final reporte = ref.watch(reporteDetalladoProvider(_id));
    // 400 del servidor (p. ej. rango mayor de 366 días): mensajes por campo.
    final errorServidor = reporte.hasError && !reporte.isLoading
        ? reporte.error
        : null;
    final mensajes400 = errorServidor is ErrorValidacion
        ? errorServidor.campos.values.expand((m) => m).join('\n')
        : '';
    return ListaAsync<ReporteDetallado>(
      key: const Key('reportes'),
      valor: reporte,
      onRefrescar: () => ref.refresh(reporteDetalladoProvider(_id).future),
      onReintentar: () => ref.invalidate(reporteDetalladoProvider(_id)),
      esVacio: (r) => r.estudiantes.isEmpty,
      mensajeVacio: TR.sinReporte,
      vacio: () => EstadoVacio(
        mensaje: TR.sinReporte,
        titulo: TE.sinProcesadasTitulo,
        decoracion: const IlustracionEstadisticas(),
        etiquetaAccion: TE.verSesiones,
        iconoAccion: Icons.event_note_rounded,
        claveAccion: const Key('vacio_ver_sesiones'),
        onAccion: widget.alVerSesiones,
      ),
      encabezado: [
        Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const TituloSeccion(TR.rango),
              CampoFecha(
                key: const Key('reporte_desde'),
                controller: _desde,
                etiqueta: TR.desde,
                obligatorio: false,
              ),
              const SizedBox(height: 12),
              CampoFecha(
                key: const Key('reporte_hasta'),
                controller: _hasta,
                etiqueta: TR.hasta,
                obligatorio: false,
              ),
              if (mensajes400.isNotEmpty)
                ErrorFormulario(
                  mensajes400,
                  key: const Key('reporte_error_servidor'),
                ),
              if (_errorRango != null)
                ErrorFormulario(
                  _errorRango!,
                  key: const Key('reporte_error_rango'),
                ),
              BotonAccion(
                key: const Key('reporte_aplicar'),
                texto: TR.aplicar,
                icono: Icons.filter_alt,
                primario: true,
                onPressed: _aplicar,
              ),
              BotonAccion(
                key: const Key('reporte_limpiar'),
                texto: TR.limpiar,
                icono: Icons.filter_alt_off,
                onPressed: _limpiar,
              ),
            ],
          ),
        ),
      ],
      construir: (r) {
        final visibles = _soloRiesgo
            ? r.estudiantes.where((e) => e.enRiesgo).toList()
            : r.estudiantes;
        return [
          _Totales(r),
          BotonExportarCsv(
            key: const Key('reporte_exportar'),
            path: ReportesRepository.csvReporte(_id),
            query: rango.query,
            nombrePorDefecto: 'asistencia-detalle-asignatura-$_id.csv',
          ),
          SwitchListTile(
            key: const Key('reporte_solo_riesgo'),
            contentPadding: EdgeInsets.zero,
            title: const Text(TR.soloEnRiesgo),
            value: _soloRiesgo,
            onChanged: (v) => setState(() => _soloRiesgo = v),
          ),
          const TituloSeccion(TR.estudiantes),
          if (visibles.isEmpty)
            const Padding(
              padding: EdgeInsets.all(16),
              child: Text(TR.sinEnRiesgo, key: Key('reporte_sin_riesgo')),
            )
          else
            LayoutBuilder(
              builder: (context, c) => c.maxWidth >= 560
                  ? _Tabla(visibles, _abrir)
                  : Column(
                      key: const Key('reporte_tarjetas'),
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        for (final e in visibles) _TarjetaEstudiante(e, _abrir),
                      ],
                    ),
            ),
        ];
      },
    );
  }
}

class _Totales extends StatelessWidget {
  const _Totales(this.r);
  final ReporteDetallado r;

  @override
  Widget build(BuildContext context) {
    return Card(
      key: const Key('reporte_totales'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Semantics(
              header: true,
              child: Text(
                TR.totales,
                style: Theme.of(context).textTheme.titleMedium,
              ),
            ),
            DatoEtiquetado(TR.sesiones, '${r.totalSesiones}'),
            DatoEtiquetado(TR.registros, '${r.registros}'),
            DatoEtiquetado(
              TR.asistencia,
              formatearPorcentaje(r.porcentajeAsistencia),
            ),
            DatoEtiquetado(
              TR.estudiantesEnRiesgo,
              '${r.estudiantesEnRiesgo} '
              '(umbral ${formatearPorcentaje(r.umbralRiesgo)})',
            ),
            const SizedBox(height: 4),
            Wrap(
              spacing: 16,
              runSpacing: 4,
              children: [
                ConteoEstado(
                  estado: EstadoAsistencia.presente,
                  cantidad: r.presentes,
                ),
                ConteoEstado(
                  estado: EstadoAsistencia.tarde,
                  cantidad: r.tardes,
                ),
                ConteoEstado(
                  estado: EstadoAsistencia.ausente,
                  cantidad: r.ausentes,
                ),
                ConteoEstado(
                  estado: EstadoAsistencia.justificado,
                  cantidad: r.justificados,
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

String _semantica(IndicadoresEstudiante e) =>
    '${e.numeroCuenta} ${e.nombreCompleto}. '
    '${TR.asistencia}: ${formatearPorcentaje(e.porcentajeAsistencia)}'
    '${e.enRiesgo ? '. ${TR.enRiesgo}' : ''}'
    '${e.matriculaActiva ? '' : '. ${TR.matriculaRetirada}'}';

/// Pantallas estrechas: una tarjeta por estudiante.
class _TarjetaEstudiante extends StatelessWidget {
  const _TarjetaEstudiante(this.e, this.onTap);
  final IndicadoresEstudiante e;
  final void Function(IndicadoresEstudiante) onTap;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Card(
      key: Key('reporte_tarjeta_${e.estudianteId}'),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          // El encabezado es el objetivo táctil (abre el historial): así queda
          // siempre visible aunque la tarjeta sea alta con texto grande.
          Semantics(
            button: true,
            label: _semantica(e),
            hint: TR.historial,
            excludeSemantics: true,
            child: InkWell(
              key: Key('reporte_estudiante_${e.estudianteId}'),
              onTap: () => onTap(e),
              child: ConstrainedBox(
                constraints: const BoxConstraints(minHeight: 48),
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(12, 12, 8, 4),
                  child: Row(
                    children: [
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              e.nombreCompleto,
                              style: tema.textTheme.titleSmall,
                            ),
                            Text(e.numeroCuenta),
                          ],
                        ),
                      ),
                      const Icon(Icons.chevron_right),
                    ],
                  ),
                ),
              ),
            ),
          ),
          Padding(
            padding: const EdgeInsets.fromLTRB(12, 0, 12, 12),
            child: BloqueIndicadores(e),
          ),
        ],
      ),
    );
  }
}

/// Pantallas anchas: tabla con scroll horizontal.
class _Tabla extends StatelessWidget {
  const _Tabla(this.estudiantes, this.onTap);
  final List<IndicadoresEstudiante> estudiantes;
  final void Function(IndicadoresEstudiante) onTap;

  @override
  Widget build(BuildContext context) {
    DataColumn col(String t, {bool num = false}) =>
        DataColumn(label: Text(t), numeric: num);
    DataCell n(Object v) => DataCell(Text('$v'));
    return Card(
      child: SingleChildScrollView(
        key: const Key('reporte_tabla'),
        scrollDirection: Axis.horizontal,
        child: DataTable(
          showCheckboxColumn: false,
          dataRowMinHeight: 48,
          dataRowMaxHeight: double.infinity,
          columns: [
            col(TR.cuenta),
            col(TR.nombre),
            col(TR.sesiones, num: true),
            col('P', num: true),
            col('T', num: true),
            col('A', num: true),
            col('J', num: true),
            col(TR.asistencia, num: true),
            col(TR.conJustificados, num: true),
            col(TR.promedioConexion, num: true),
            col(''),
          ],
          rows: [
            for (final e in estudiantes)
              DataRow(
                key: ValueKey('reporte_fila_${e.estudianteId}'),
                onSelectChanged: (_) => onTap(e),
                cells: [
                  DataCell(
                    Semantics(
                      label: _semantica(e),
                      child: Text(
                        e.numeroCuenta,
                        key: Key('reporte_estudiante_${e.estudianteId}'),
                      ),
                    ),
                  ),
                  DataCell(Text(e.nombreCompleto)),
                  n(e.sesiones),
                  n(e.presentes),
                  n(e.tardes),
                  n(e.ausentes),
                  n(e.justificados),
                  n(formatearPorcentaje(e.porcentajeAsistencia)),
                  n(formatearPorcentaje(e.porcentajeAsistenciaConJustificados)),
                  n(formatearPorcentaje(e.promedioConexion)),
                  DataCell(
                    Column(
                      mainAxisAlignment: MainAxisAlignment.center,
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        if (e.enRiesgo)
                          const Marca(
                            texto: TR.enRiesgo,
                            icono: Icons.warning_amber,
                            error: true,
                          ),
                        if (!e.matriculaActiva)
                          const Marca(
                            texto: TR.matriculaRetirada,
                            icono: Icons.person_off_outlined,
                          ),
                      ],
                    ),
                  ),
                ],
              ),
          ],
        ),
      ),
    );
  }
}
