// QA Fase 13 - Parte 1 (Docente): inicio -> asignatura -> crear sesion [QA] ->
// reunion -> iniciar -> escenario llegada-tarde (Escalado) -> participaciones ->
// no identificados -> finalizar -> vista previa -> procesar (MARGEN_EVENTOS_PENDIENTE).
// Solo en emulator-5556, API real, Zoom SIMULADO.
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'ayudas_guiada.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('f13-1: docente02 crea, simula y finaliza', (t) async {
    await iniciarComo(t, 'docente02');
    await esperar(t, k('tarjeta_mis_asignaturas'));
    dato('docenteHero', textosDe(t, k('tarjeta_mis_asignaturas')));
    dato('docenteAsignaturas', claves(t, 'inicio_asignatura_'));
    await toc(t, 'nav_seccion');
    await esperar(t, k('mis_asignaturas_docente'));
    dato('docenteListaAsignaturas', claves(t, 'asignatura_'));
    await abrirAsignatura(t);

    await toc(t, 'fab_nueva_sesion');
    final inicio = DateTime.now().add(const Duration(minutes: 2));
    await escribir(t, 'sesion_titulo', tituloSesion);
    await escribir(t, 'sesion_fecha',
        '${dosDigitos(inicio.day)}/${dosDigitos(inicio.month)}/${inicio.year}');
    await escribir(t, 'sesion_hora', '${dosDigitos(inicio.hour)}:${dosDigitos(inicio.minute)}');
    await escribir(t, 'sesion_duracion', '15');
    await toc(t, 'sesion_guardar');
    await esperar(t, find.text(tituloSesion));
    dato('inicioLocalEscrito', '${dosDigitos(inicio.hour)}:${dosDigitos(inicio.minute)}');

    await abrirSesionQa(t);
    dato('estadoTrasCrear', textosDe(t, k('sesion_estado')));
    await toc(t, 'reunion_crear');
    await esperar(t, k('reunion_datos'));
    expect(find.descendant(of: k('seccion_reunion'), matching: k('distintivo_simulado')),
        findsOneWidget);
    dato('reunion', textosDe(t, k('reunion_datos')));

    await toc(t, 'accion_iniciar');
    await toc(t, 'confirmacion_aceptar');
    await esperar(t, k('accion_finalizar'));
    dato('estadoTrasIniciar', textosDe(t, k('sesion_estado')));
    await t.pump(const Duration(seconds: 60));
    await t.pumpAndSettle();

    await toc(t, 'simulador_escenario');
    await toc(t, 'escenario_llegada-tarde');
    await esperar(t, k('resultado_ingesta'));
    dato('resultadoIngesta', textosDe(t, k('resultado_ingesta')));
    await toc(t, 'resultado_cerrar');

    await toc(t, 'seccion_participaciones');
    await esperar(t, find.byWidgetPredicate((w) {
      final key = w.key;
      return key is ValueKey<String> && key.value.startsWith('participacion_');
    }));
    dato('participaciones', claves(t, 'participacion_'));
    await toc(t, 'seccion_no_identificados');
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    dato('noIdentificados', claves(t, 'no_identificado_'));

    await toc(t, 'accion_finalizar');
    await toc(t, 'confirmacion_aceptar');
    await esperar(t, k('accion_procesar'));
    dato('estadoTrasFinalizar', textosDe(t, k('sesion_estado')));

    await toc(t, 'accion_vista_previa');
    await esperar(t, k('vista_previa'));
    expect(k('advertencia_margen'), findsOneWidget);
    dato('vistaPreviaResumen', textosDe(t, k('asistencia_resumen')));
    expect(claves(t, 'ajustar_'), isEmpty);

    await toc(t, 'asistencia_procesar');
    await toc(t, 'confirmacion_aceptar');
    await esperar(t, k('dialogo_error'));
    final mensaje = textosDe(t, k('dialogo_error_mensaje'));
    dato('mensajeMargen', mensaje);
    expect(mensaje, contains('Disponible desde'));
    await toc(t, 'dialogo_error_cerrar');
    await cerrarSesion(t);
  });
}
