// QA Fase 13 - Parte 3 (Administrador, tras FinReal + 15 min): procesar con
// confirmacion de sesion corta -> lista con explicacion -> ajuste manual a Justificado
// del estudiante01 -> historial -> recalcular. Solo en emulator-5556, API real.
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'ayudas_guiada.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('f13-3: admin procesa, ajusta y recalcula', (t) async {
    await iniciarComo(t, 'admin');
    await toc(t, 'tarjeta_asignaturas');
    await esperar(t, k('asignaturas_admin'));
    await abrirAsignatura(t);
    await abrirSesionQa(t);
    expect(k('accion_procesar'), findsOneWidget);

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

    // Ajuste manual del estudiante01 (Id 1) a Justificado.
    expect(estados.containsKey('1'), isTrue);
    await toc(t, 'ajustar_1');
    await toc(t, 'ajuste_guardar');
    expect(k('ajuste_error'), findsOneWidget);
    await toc(t, 'ajuste_estado_Justificado');
    await escribir(t, 'ajuste_motivo', '[QA] Constancia de prueba integral');
    await toc(t, 'ajuste_guardar');
    await esperar(t, k('ajuste_manual_1'));
    dato('ajustado', {'estudiante': '1', 'estado': textosDe(t, k('asistencia_estado_1'))});
    expect(textosDe(t, k('asistencia_estado_1')), contains('Justificado'));

    await toc(t, 'historial_1');
    await esperar(t, k('dialogo_historial'));
    dato('historial', textosDe(t, k('dialogo_historial')));
    await toc(t, 'historial_cerrar');

    await toc(t, 'asistencia_recalcular');
    await toc(t, 'confirmacion_aceptar');
    await esperar(t, k('resultado_recalculo'));
    dato('recalculo', textosDe(t, k('resultado_recalculo')));
    await toc(t, 'resultado_cerrar');
    expect(k('ajuste_manual_1'), findsOneWidget);
    expect(textosDe(t, k('asistencia_estado_1')), contains('Justificado'));
    dato('resumenFinal', textosDe(t, k('asistencia_resumen')));
    await cerrarSesion(t);
  });
}
