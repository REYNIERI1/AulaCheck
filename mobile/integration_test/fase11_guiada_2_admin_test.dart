// QA Fase 11 - Prueba guiada, parte 2 (Administrador), tras FinReal + 15 min:
// procesar con confirmacion de sesion corta -> lista con explicacion -> ajuste
// manual a Justificado -> historial -> recalcular -> dashboard con datos.
// Solo en emulator-5556, con la API real. Requiere la sesion creada por la parte 1.
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'ayudas_guiada.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('guiada 2: admin procesa, ajusta, recalcula y ve el dashboard', (t) async {
    await iniciarComo(t, 'admin');
    expect(k('inicio_administrador'), findsOneWidget);
    await toc(t, 'tarjeta_asignaturas');
    await esperar(t, k('asignaturas_admin'));
    await abrirAsignatura(t);
    await abrirSesionQa(t);
    expect(k('accion_procesar'), findsOneWidget);

    // Procesar: la sesion duro menos del minimo -> confirmacion del Administrador.
    await toc(t, 'accion_procesar');
    await toc(t, 'confirmacion_aceptar');
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    final pidioCorta = k('dialogo_confirmacion').evaluate().isNotEmpty;
    dato('pidioConfirmacionSesionCorta', pidioCorta);
    if (pidioCorta) await toc(t, 'confirmacion_aceptar');
    if (k('dialogo_error').evaluate().isNotEmpty) {
      fail('Procesar fallo: ${textosDe(t, k('dialogo_error_mensaje'))}');
    }
    await esperar(t, k('accion_ver_asistencia'));
    dato('estadoTrasProcesar', textosDe(t, k('sesion_estado')));

    // Lista con explicacion.
    await toc(t, 'accion_ver_asistencia');
    await esperar(t, k('asistencia_procesada'));
    dato('resumen', textosDe(t, k('asistencia_resumen')));
    final filas = claves(t, 'asistencia_estado_');
    expect(filas, isNotEmpty);
    final estados = <String, String>{};
    final explicaciones = <String, String>{};
    for (final f in filas) {
      final id = f.substring('asistencia_estado_'.length);
      estados[id] = textosDe(t, k(f));
      explicaciones[id] = textosDe(t, k('explicacion_$id'));
    }
    dato('estados', estados);
    dato('explicaciones', explicaciones);
    expect(explicaciones.values.every((e) => e.trim().isNotEmpty), isTrue);

    // Ajuste manual a Justificado del primer estudiante que no lo este.
    final id = estados.entries.firstWhere((e) => !e.value.contains('Justificado')).key;
    await toc(t, 'ajustar_$id');
    await toc(t, 'ajuste_guardar');
    expect(k('ajuste_error'), findsOneWidget); // estado obligatorio
    await toc(t, 'ajuste_estado_Justificado');
    await escribir(t, 'ajuste_motivo', '[QA] Constancia de prueba guiada');
    await toc(t, 'ajuste_guardar');
    await esperar(t, k('ajuste_manual_$id'));
    dato('ajustado', {'estudiante': id, 'estado': textosDe(t, k('asistencia_estado_$id'))});
    expect(textosDe(t, k('asistencia_estado_$id')), contains('Justificado'));

    await toc(t, 'historial_$id');
    await esperar(t, k('dialogo_historial'));
    dato('historial', textosDe(t, k('dialogo_historial')));
    await toc(t, 'historial_cerrar');

    // Recalcular: el ajuste manual se conserva.
    await toc(t, 'asistencia_recalcular');
    await toc(t, 'confirmacion_aceptar');
    await esperar(t, k('resultado_recalculo'));
    dato('recalculo', textosDe(t, k('resultado_recalculo')));
    await toc(t, 'resultado_cerrar');
    expect(k('ajuste_manual_$id'), findsOneWidget);
    expect(textosDe(t, k('asistencia_estado_$id')), contains('Justificado'));
    dato('resumenFinal', textosDe(t, k('asistencia_resumen')));

    // Dashboard de la asignatura con datos.
    await toc(t, 'boton_volver');
    await toc(t, 'boton_volver');
    await toc(t, 'tab_dashboard');
    await esperar(t, k('dash_sesiones'));
    dato('dashSesiones', textosDe(t, k('dash_sesiones')));
    dato('dashAsistencia', textosDe(t, k('dash_asistencia')));
    dato('dashRiesgo', textosDe(t, k('dash_riesgo')));
    expect(k('dash_barras'), findsOneWidget);
    await t.ensureVisible(k('dash_leyenda'));
    await t.pumpAndSettle();
    expect(k('dash_dona'), findsOneWidget);
    dato('dashLeyenda', textosDe(t, k('dash_leyenda')));
    dato('dashEnRiesgo', claves(t, 'riesgo_'));

    await cerrarSesion(t);
  });
}
