// QA Fase 13 - Parte 4 (Docente, tras procesar): dashboard, reportes con rango y
// "Solo en riesgo", historial del estudiante y los 3 CSV REALES (descarga y guardado
// reales en el dispositivo; solo la hoja de compartir esta SIMULADA).
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'ayudas_guiada.dart';
import 'ayudas_f13.dart';

const cabAsignatura = [
  'NumeroCuenta', 'NombreCompleto', 'MatriculaActiva', 'Sesiones', 'Presentes', 'Tardes',
  'Ausentes', 'Justificados', 'PorcentajeAsistencia', 'PorcentajeConJustificados',
  'PromedioConexion', 'MinutosConectados', 'EnRiesgo',
];
const cabSesion = [
  'NumeroCuenta', 'NombreCompleto', 'Estado', 'PrimeraEntradaUtc', 'UltimaSalidaUtc',
  'MinutosConectado', 'PorcentajeConexion', 'Reconexiones', 'AjusteManual', 'Explicacion',
];
const cabHistorial = [
  'Asignatura', 'Sesion', 'InicioRealUtc', 'Estado', 'PorcentajeConexion',
  'MinutosConectado', 'AjusteManual', 'Explicacion',
];

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('f13-4: docente02 reportes, historial y CSV', (t) async {
    final salida = SalidaCaptura();
    await iniciarConSalida(t, 'docente02', salida);
    await esperar(t, k('tarjeta_mis_asignaturas'));
    dato('docenteHero', textosDe(t, k('tarjeta_mis_asignaturas')));
    await toc(t, 'nav_seccion');
    await abrirAsignatura(t);

    // Dashboard.
    await toc(t, 'tab_dashboard');
    await esperar(t, k('dash_sesiones'));
    dato('dashSesiones', textosDe(t, k('dash_sesiones')));
    dato('dashAsistencia', textosDe(t, k('dash_asistencia')));
    dato('dashRiesgo', textosDe(t, k('dash_riesgo')));
    await t.ensureVisible(k('dash_leyenda'));
    await t.pumpAndSettle();
    dato('dashLeyenda', textosDe(t, k('dash_leyenda')));
    dato('dashEnRiesgo', claves(t, 'riesgo_'));

    // Reportes: rango sin sesiones, luego un rango que incluye hoy.
    await toc(t, 'tab_reportes');
    await esperar(t, k('reporte_totales'));
    dato('reporteTotalesSinRango', textosDe(t, k('reporte_totales')));
    final hoy = DateTime.now();
    await escribir(t, 'reporte_desde', '01/11/2026');
    await escribir(t, 'reporte_hasta', '10/11/2026');
    await toc(t, 'reporte_aplicar');
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    dato('reporteRangoSinDatos', {
      'totales': k('reporte_totales').evaluate().isNotEmpty
          ? textosDe(t, k('reporte_totales'))
          : null,
      'vacio': k('estado_vacio').evaluate().isNotEmpty,
    });
    await escribir(t, 'reporte_desde', fechaLocal(hoy.subtract(const Duration(days: 1))));
    await escribir(t, 'reporte_hasta', fechaLocal(hoy.add(const Duration(days: 1))));
    await toc(t, 'reporte_aplicar');
    await esperar(t, k('reporte_totales'));
    dato('reporteTotalesRango', textosDe(t, k('reporte_totales')));
    dato('reporteTarjetas', claves(t, 'reporte_tarjeta_'));
    for (final id in claves(t, 'reporte_tarjeta_')) {
      dato('reporte_$id', textosDe(t, k(id)));
    }
    // Solo en riesgo.
    await toc(t, 'reporte_solo_riesgo');
    dato('soloRiesgoTarjetas', claves(t, 'reporte_tarjeta_'));
    await toc(t, 'reporte_solo_riesgo');

    // CSV 1: reporte de la asignatura (con el rango vigente).
    await toc(t, 'reporte_exportar');
    await t.pump(const Duration(seconds: 3));
    await t.pumpAndSettle();
    expect(salida.rutas.length, 1);
    dato('avisoExportacion1', textosDe(t, find.byType(SnackBar)));
    publicarCsv('csvAsignatura', salida.rutas[0], cabAsignatura);
    await sinAvisos(t);

    // Historial del estudiante01 + CSV 2.
    await toc(t, 'reporte_estudiante_1');
    await esperar(t, k('historial_estudiante'));
    dato('historialIndicadores', textosDe(t, k('historial_indicadores')));
    for (final id in claves(t, 'registro_estado_')) {
      dato(id, textosDe(t, k(id)));
    }
    for (final id in claves(t, 'registro_explicacion_')) {
      dato(id, textosDe(t, k(id)));
    }
    dato('historialAjuste', claves(t, 'registro_ajuste_'));
    await toc(t, 'historial_exportar');
    await t.pump(const Duration(seconds: 3));
    await t.pumpAndSettle();
    expect(salida.rutas.length, 2);
    publicarCsv('csvHistorial', salida.rutas[1], cabHistorial);
    await sinAvisos(t);
    await toc(t, 'boton_volver');

    // CSV 3: asistencia de la sesion.
    await toc(t, 'tab_sesiones');
    await abrirSesionQa(t);
    await toc(t, 'accion_ver_asistencia');
    await esperar(t, k('asistencia_procesada'));
    await toc(t, 'asistencia_exportar');
    await t.pump(const Duration(seconds: 3));
    await t.pumpAndSettle();
    expect(salida.rutas.length, 3);
    publicarCsv('csvSesion', salida.rutas[2], cabSesion);
    dato('compartirSimulado', salida.compartidos);

    // Limpieza de los archivos exportados (directorio de la app).
    for (final r in salida.rutas) {
      File(r).deleteSync();
    }
    dato('archivosBorrados', salida.rutas.every((r) => !File(r).existsSync()));
    await cerrarSesion(t);
  });
}
