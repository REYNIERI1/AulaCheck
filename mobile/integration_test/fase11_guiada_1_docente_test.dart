// QA Fase 11 - Prueba guiada, parte 1 (Docente): login -> asignatura -> crear
// sesion [QA] -> reunion simulada -> iniciar -> escenario -> participaciones ->
// vincular un no identificado -> finalizar -> vista previa (margen) -> procesar
// (MARGEN_EVENTOS_PENDIENTE).
// Solo en emulator-5556, con la API real y Zoom SIMULADO. Ver docs/qa/fase-11-resultados.md.
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'ayudas_guiada.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('guiada 1: docente02 crea, simula, vincula y finaliza', (t) async {
    await iniciarComo(t, 'docente02');
    expect(k('inicio_docente'), findsOneWidget);
    await toc(t, 'nav_seccion');
    await abrirAsignatura(t);

    // Crear la sesion: empieza en ~2 minutos (hora local del dispositivo).
    await toc(t, 'fab_nueva_sesion');
    final inicio = DateTime.now().add(const Duration(minutes: 2));
    await escribir(t, 'sesion_titulo', tituloSesion);
    await escribir(t, 'sesion_fecha',
        '${dosDigitos(inicio.day)}/${dosDigitos(inicio.month)}/${inicio.year}');
    await escribir(t, 'sesion_hora', '${dosDigitos(inicio.hour)}:${dosDigitos(inicio.minute)}');
    await escribir(t, 'sesion_duracion', '15');
    await toc(t, 'sesion_guardar');
    await esperar(t, find.text(tituloSesion));
    expect(k('formulario_sesion'), findsNothing);
    dato('inicioLocalEscrito',
        '${dosDigitos(inicio.hour)}:${dosDigitos(inicio.minute)}');

    await abrirSesionQa(t);
    dato('estadoTrasCrear', textosDe(t, k('sesion_estado')));
    expect(k('accion_iniciar'), findsOneWidget);

    // Reunion simulada (siempre con el distintivo de datos simulados).
    await toc(t, 'reunion_crear');
    await esperar(t, k('reunion_datos'));
    expect(find.descendant(of: k('seccion_reunion'), matching: k('distintivo_simulado')),
        findsOneWidget);
    dato('reunion', textosDe(t, k('reunion_datos')));

    // Iniciar (dentro de la ventana de 60 min antes del inicio programado).
    await toc(t, 'accion_iniciar');
    await toc(t, 'confirmacion_aceptar');
    await esperar(t, k('accion_finalizar'));
    dato('estadoTrasIniciar', textosDe(t, k('sesion_estado')));

    // Deja correr la clase un minuto para que el escenario escalado tenga duracion.
    await t.pump(const Duration(seconds: 60));
    await t.pumpAndSettle();

    await toc(t, 'simulador_escenario');
    await toc(t, 'escenario_no-identificados');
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
    final antes = claves(t, 'no_identificado_');
    dato('noIdentificadosAntes', antes);
    if (antes.isNotEmpty) {
      final id = antes.first.substring('no_identificado_'.length);
      await toc(t, 'vincular_$id');
      await esperar(t, k('dialogo_vincular'));
      final candidatos = claves(t, 'vincular_estudiante_');
      expect(candidatos, isNotEmpty);
      // El ultimo de la lista: es menos probable que ya participe en el escenario.
      dato('vinculado', {'participante': id, 'estudiante': candidatos.last});
      await toc(t, candidatos.last);
      await t.pump(const Duration(seconds: 2));
      await t.pumpAndSettle();
      dato('avisoVincular', textosDe(t, find.byType(SnackBar)));
      await sinAvisos(t);
      final despues = claves(t, 'no_identificado_');
      dato('noIdentificadosDespues', despues);
      expect(despues, isNot(contains(antes.first)));
      dato('participacionesTrasVincular', claves(t, 'participacion_'));
    }

    // Finalizar.
    await toc(t, 'accion_finalizar');
    await toc(t, 'confirmacion_aceptar');
    await esperar(t, k('accion_procesar'));
    dato('estadoTrasFinalizar', textosDe(t, k('sesion_estado')));

    // Vista previa con la advertencia del margen de 15 min.
    await toc(t, 'accion_vista_previa');
    await esperar(t, k('vista_previa'));
    expect(k('advertencia_margen'), findsOneWidget);
    dato('vistaPreviaResumen', textosDe(t, k('asistencia_resumen')));
    dato('vistaPreviaFilas', claves(t, 'asistencia_estado_'));
    expect(claves(t, 'ajustar_'), isEmpty);

    // Procesar dentro del margen: MARGEN_EVENTOS_PENDIENTE.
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
