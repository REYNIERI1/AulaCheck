import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/theme/colores_asistencia.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/icono_texto.dart';
import '../../inicio/presentation/comunes_inicio.dart';
import '../data/exportador_csv.dart';
import '../domain/modelos_reportes.dart';

/// Registro de una sesión: título, fecha local, estado (color + ícono),
/// conexión, marca "Ajuste manual" y la explicación del cálculo.
class TarjetaRegistro extends StatelessWidget {
  const TarjetaRegistro(this.r, {super.key, this.mostrarAsignatura = false});
  final RegistroAsistencia r;
  final bool mostrarAsignatura;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final e = r.estado;
    final color = e?.colorEn(context) ?? tema.colorScheme.onSurface;
    return Card(
      key: Key('registro_${r.sesionId}'),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (mostrarAsignatura && r.asignaturaCodigo.isNotEmpty)
              Text(
                r.asignaturaCodigo,
                style: tema.textTheme.labelLarge?.copyWith(
                  color: tema.colorScheme.primary,
                ),
              ),
            Text(r.titulo, style: tema.textTheme.titleSmall),
            if (r.inicioRealUtc != null)
              IconoTexto(
                icono: Icons.event,
                texto: formatearFechaHora(r.inicioRealUtc!),
              ),
            const SizedBox(height: 4),
            Wrap(
              spacing: 16,
              runSpacing: 4,
              children: [
                Semantics(
                  label: 'Estado: ${e?.etiqueta ?? r.estadoApi}',
                  excludeSemantics: true,
                  child: IconoTexto(
                    key: Key('registro_estado_${r.sesionId}'),
                    icono: e?.icono ?? Icons.help_outline,
                    texto: e?.etiqueta ?? r.estadoApi,
                    color: color,
                    estilo: TextStyle(
                      color: color,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                if (r.esAjusteManual)
                  IconoTexto(
                    key: Key('registro_ajuste_${r.sesionId}'),
                    icono: Icons.edit_note,
                    texto: TR.ajusteManual,
                  ),
              ],
            ),
            const SizedBox(height: 4),
            Text(
              'Conexión: ${formatearPorcentaje(r.porcentajeConexion)} · '
              '${formatearNumero(r.minutosConectado)} min',
            ),
            if (r.explicacion.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(
                  r.explicacion,
                  key: Key('registro_explicacion_${r.sesionId}'),
                  style: tema.textTheme.bodySmall?.copyWith(
                    color: tema.colorScheme.onSurfaceVariant,
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

/// Marca con ícono y texto (p. ej. "En riesgo", "Matrícula retirada").
class Marca extends StatelessWidget {
  const Marca({
    super.key,
    required this.texto,
    required this.icono,
    this.error = false,
  });
  final String texto;
  final IconData icono;
  final bool error;

  @override
  Widget build(BuildContext context) {
    final e = Theme.of(context).colorScheme;
    final color = error ? e.error : e.onSurfaceVariant;
    return IconoTexto(
      icono: icono,
      texto: texto,
      color: color,
      estilo: TextStyle(color: color, fontWeight: FontWeight.w600),
    );
  }
}

/// Indicadores de un estudiante en una asignatura: %, conteos y marcas.
class BloqueIndicadores extends StatelessWidget {
  const BloqueIndicadores(this.i, {super.key});
  final IndicadoresEstudiante i;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (i.enRiesgo || !i.matriculaActiva)
          Wrap(
            spacing: 16,
            runSpacing: 4,
            children: [
              if (i.enRiesgo)
                const Marca(
                  texto: TR.enRiesgo,
                  icono: Icons.warning_amber,
                  error: true,
                ),
              if (!i.matriculaActiva)
                const Marca(
                  texto: TR.matriculaRetirada,
                  icono: Icons.person_off_outlined,
                ),
            ],
          ),
        DatoEtiquetado(TR.sesiones, '${i.sesiones}'),
        DatoEtiquetado(
          TR.asistencia,
          formatearPorcentaje(i.porcentajeAsistencia),
        ),
        DatoEtiquetado(
          TR.conJustificados,
          formatearPorcentaje(i.porcentajeAsistenciaConJustificados),
        ),
        DatoEtiquetado(
          TR.promedioConexion,
          formatearPorcentaje(i.promedioConexion),
        ),
        const SizedBox(height: 4),
        Wrap(
          spacing: 16,
          runSpacing: 4,
          children: [
            ConteoEstado(
              estado: EstadoAsistencia.presente,
              cantidad: i.presentes,
            ),
            ConteoEstado(estado: EstadoAsistencia.tarde, cantidad: i.tardes),
            ConteoEstado(
              estado: EstadoAsistencia.ausente,
              cantidad: i.ausentes,
            ),
            ConteoEstado(
              estado: EstadoAsistencia.justificado,
              cantidad: i.justificados,
            ),
          ],
        ),
      ],
    );
  }
}

/// Botón "Exportar CSV": descarga, guarda y abre la hoja de compartir mediante
/// [ExportadorCsv]. Sin doble envío. El contenido nunca se muestra.
class BotonExportarCsv extends ConsumerStatefulWidget {
  const BotonExportarCsv({
    super.key,
    required this.path,
    required this.nombrePorDefecto,
    this.query,
  });

  final String path;
  final String nombrePorDefecto;
  final Map<String, dynamic>? query;

  @override
  ConsumerState<BotonExportarCsv> createState() => _BotonExportarCsvState();
}

class _BotonExportarCsvState extends ConsumerState<BotonExportarCsv> {
  bool _exportando = false;

  Future<void> _exportar() async {
    if (_exportando) return;
    quitarAvisos(context);
    setState(() => _exportando = true);
    ArchivoExportado? archivo;
    Object? error;
    try {
      archivo = await ref
          .read(exportadorCsvProvider)
          .exportar(
            widget.path,
            query: widget.query,
            nombrePorDefecto: widget.nombrePorDefecto,
          );
    } catch (e) {
      error = e;
    }
    if (!mounted) return;
    setState(() => _exportando = false);
    if (archivo != null) {
      avisar(
        context,
        archivo.ruta.startsWith(rutaDescargas)
            ? TR.guardadoEnDescargas(archivo.nombre)
            : TR.exportado(archivo.nombre),
      );
    } else if (error != null) {
      await mostrarErrorDialogo(context, mapearError(error));
    }
  }

  @override
  Widget build(BuildContext context) {
    return BotonAccion(
      texto: _exportando ? TR.exportando : TR.exportarCsv,
      icono: Icons.file_download_outlined,
      onPressed: _exportando ? null : _exportar,
    );
  }
}
