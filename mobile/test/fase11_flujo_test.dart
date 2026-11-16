// QA Fase 11 - Flujo guiado completo con API falsa (base: prueba de flutter-dev),
// en x1,0 claro y x2,0 oscuro 320x640 sin desbordes.
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';
import 'helpers/backend_fase11.dart';

void main() {
  for (final cfg in [(1.0, ThemeMode.light), (2.0, ThemeMode.dark)]) {
    testWidgets('Docente: flujo guiado x${cfg.$1}', (t) async {
      final b = Backend();
      final m = await montar(t, (o) => b.manejar(o, 'Docente'),
          almacen: almacenConSesion('Docente'), escala: cfg.$1, tema: cfg.$2);
      if (cfg.$1 > 1) await pequeno(t);
      await toc(t, 'nav_seccion');
      await toc(t, 'asignatura_11');
      expect(k('detalle_asignatura'), findsOneWidget);
      sinErrores(t);
      expect(k('sesion_5'), findsOneWidget);
      // paginacion y filtro
      await toc(t, 'cargar_mas');
      expect(k('sesion_6'), findsOneWidget);
      expect(k('cargar_mas'), findsNothing);
      await toc(t, 'filtro_Cancelada');
      expect(k('estado_vacio'), findsOneWidget);
      await toc(t, 'filtro_todas');
      sinErrores(t);
      // crear sesion: validacion, conflicto, exito
      await toc(t, 'fab_nueva_sesion');
      await toc(t, 'sesion_guardar');
      expect(find.text('Ingrese el título.'), findsOneWidget);
      sinErrores(t);
      await escribir(t, k('sesion_titulo'), 'choque');
      await escribir(t, k('sesion_fecha'), '20/11/2026');
      await escribir(t, k('sesion_hora'), '10:00');
      await toc(t, 'sesion_guardar');
      expect(find.text('Choca con la sesion 5 (16:00-17:40).'), findsOneWidget);
      sinErrores(t);
      await escribir(t, k('sesion_titulo'), 'Nueva');
      await toc(t, 'sesion_guardar');
      expect(k('formulario_sesion'), findsNothing);
      final cuerpo = b.cuerpos['POST /api/asignaturas/11/sesiones'] as Map;
      expect(cuerpo['inicioProgramadoUtc'], endsWith('Z'));
      expect(cuerpo['toleranciaMinutos'], isNull);
      // recurrentes
      await toc(t, 'boton_recurrentes');
      await escribir(t, k('rec_titulo'), 'Serie');
      await escribir(t, k('rec_fecha_inicio'), '16/11/2026');
      await escribir(t, k('rec_fecha_fin'), '16/12/2026');
      await escribir(t, k('rec_hora'), '19:00');
      await toc(t, 'rec_guardar');
      expect(find.text('Seleccione al menos un día.'), findsOneWidget);
      await toc(t, 'rec_dia_Miercoles');
      sinErrores(t);
      await toc(t, 'rec_guardar');
      expect(find.text('Se crearon 8 sesiones.'), findsOneWidget);
      expect((b.cuerpos['POST /api/asignaturas/11/sesiones/recurrentes'] as Map)['diasSemana'], ['Miercoles']);
      sinErrores(t);
      // dashboard vacio y parametros solo lectura
      await toc(t, 'tab_dashboard');
      expect(find.descendant(of: k('dashboard'), matching: k('estado_vacio')), findsOneWidget);
      await toc(t, 'tab_parametros');
      expect(k('parametros_solo_lectura'), findsOneWidget);
      expect(k('parametros_guardar'), findsNothing);
      sinErrores(t);
      await toc(t, 'tab_sesiones');
      // detalle de sesion
      await toc(t, 'sesion_5');
      expect(k('detalle_sesion'), findsOneWidget);
      expect(k('distintivo_simulado'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'reunion_crear');
      expect(k('reunion_datos'), findsOneWidget);
      expect(k('simulador_no_disponible'), findsOneWidget);
      await toc(t, 'accion_iniciar');
      await toc(t, 'confirmacion_aceptar');
      expect(k('accion_finalizar'), findsOneWidget);
      sinErrores(t);
      // simulador
      await toc(t, 'simulador_escenario');
      sinErrores(t);
      await toc(t, 'escenario_no-identificados');
      expect(k('resultado_ingesta'), findsOneWidget);
      expect(find.textContaining('SALIDA_SIN_ENTRADA: 1'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'resultado_cerrar');
      await toc(t, 'simulador_aleatorio');
      await escribir(t, k('aleatorio_participantes'), '99');
      await toc(t, 'aleatorio_generar');
      expect(find.text('Debe estar entre 1 y 60.'), findsOneWidget);
      sinErrores(t);
      await escribir(t, k('aleatorio_participantes'), '12');
      await toc(t, 'aleatorio_generar');
      await toc(t, 'resultado_cerrar');
      expect((b.cuerpos['POST /api/sesiones/5/simulador/zoom/aleatorio'] as Map)['participantes'], 12);
      // secciones
      await toc(t, 'seccion_participaciones');
      expect(k('participacion_7'), findsOneWidget);
      await toc(t, 'seccion_linea_tiempo');
      expect(k('evento_1'), findsOneWidget);
      await toc(t, 'seccion_auditoria');
      expect(k('auditoria_1'), findsOneWidget);
      await toc(t, 'seccion_no_identificados');
      sinErrores(t);
      await toc(t, 'vincular_inv-1');
      await toc(t, 'vincular_estudiante_7');
      expect(k('no_identificado_inv-1'), findsNothing);
      sinErrores(t);
      // finalizar, vista previa, procesar
      await toc(t, 'accion_finalizar');
      await toc(t, 'confirmacion_aceptar');
      expect(k('accion_procesar'), findsOneWidget);
      await toc(t, 'accion_vista_previa');
      expect(k('advertencia_margen'), findsOneWidget);
      expect(k('asistencia_7'), findsOneWidget);
      expect(k('ajustar_7'), findsNothing);
      sinErrores(t);
      await toc(t, 'asistencia_procesar');
      await toc(t, 'confirmacion_aceptar');
      expect(find.textContaining('Disponible desde'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'dialogo_error_cerrar');
      await toc(t, 'asistencia_procesar');
      await toc(t, 'confirmacion_aceptar');
      expect(find.textContaining('Solo un Administrador'), findsOneWidget);
      await toc(t, 'dialogo_error_cerrar');
      await toc(t, 'asistencia_procesar');
      await toc(t, 'confirmacion_aceptar');
      expect(k('asistencia_procesada'), findsOneWidget);
      sinErrores(t);
      // ajuste
      await toc(t, 'ajustar_7');
      await toc(t, 'ajuste_guardar');
      expect(k('ajuste_error'), findsOneWidget);
      await toc(t, 'ajuste_estado_Ausente');
      await escribir(t, k('ajuste_motivo'), 'Constancia medica');
      await toc(t, 'ajuste_guardar');
      expect(find.text('El estudiante ya tiene ese estado.'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'ajuste_estado_Justificado');
      await toc(t, 'ajuste_guardar');
      expect(k('ajuste_manual_7'), findsOneWidget);
      await toc(t, 'historial_7');
      expect(k('ajuste_1'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'historial_cerrar');
      await toc(t, 'asistencia_recalcular');
      await toc(t, 'confirmacion_aceptar');
      expect(k('resultado_recalculo'), findsOneWidget);
      expect(find.textContaining('Ausente → Tarde'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'resultado_cerrar');
      // volver al detalle y a la asignatura: dashboard con datos
      await toc(t, 'boton_volver');
      expect(k('accion_ver_asistencia'), findsOneWidget);
      await toc(t, 'boton_volver');
      await toc(t, 'tab_dashboard');
      expect(k('dash_barras'), findsOneWidget);
      expect(k('dash_dona'), findsOneWidget);
      await t.ensureVisible(k('riesgo_7'));
      await t.pumpAndSettle();
      sinErrores(t);
      expect(m.api.llamadas.length, greaterThan(20));
    });
  }

  testWidgets('Administrador: lista, parametros editables y sesion corta', (t) async {
    final b = Backend()..estado = 'Finalizada'..reunion = true..procesarIntentos = 1;
    await montar(t, (o) => b.manejar(o, 'Administrador'), almacen: almacenConSesion('Administrador'), escala: 2.0);
    await pequeno(t);
    await toc(t, 'tarjeta_asignaturas');
    expect(k('asignaturas_admin'), findsOneWidget);
    await toc(t, 'asignatura_11');
    await toc(t, 'tab_parametros');
    await escribir(t, k('parametros_tolerancia'), '99');
    await toc(t, 'parametros_guardar');
    expect(find.text('La tolerancia debe estar entre 0 y 60 minutos.'), findsOneWidget);
    await escribir(t, k('parametros_tolerancia'), '15');
    await toc(t, 'parametros_guardar');
    expect((b.cuerpos['PUT /api/asignaturas/11/parametros-asistencia'] as Map)['toleranciaMinutosPredeterminada'], 15);
    sinErrores(t);
    await toc(t, 'tab_sesiones');
    await toc(t, 'sesion_5');
    await toc(t, 'accion_procesar');
    await toc(t, 'confirmacion_aceptar');
    expect(find.textContaining('¿Confirma que desea procesarla'), findsOneWidget);
    sinErrores(t);
    await toc(t, 'confirmacion_aceptar');
    expect((b.cuerpos['POST /api/sesiones/5/asistencia/procesar'] as Map)['confirmarSesionCorta'], true);
    expect(k('accion_ver_asistencia'), findsOneWidget);
    sinErrores(t);
  });

  testWidgets('TRANSICION_NO_PERMITIDA refresca y muestra el estado actual', (t) async {
    final b = Backend()..estado = 'EnCurso'..reunion = true;
    await montar(t, (o) => b.manejar(o, 'Docente'), almacen: almacenConSesion('Docente'));
    await toc(t, 'nav_seccion');
    await toc(t, 'asignatura_11');
    await toc(t, 'sesion_5');
    b.estado = 'Finalizada'; // otro cliente la finalizo
    await toc(t, 'accion_finalizar');
    await toc(t, 'confirmacion_aceptar');
    expect(find.textContaining('Estado actual: Finalizada'), findsOneWidget);
    await toc(t, 'dialogo_error_cerrar');
    expect(k('accion_procesar'), findsOneWidget);
    sinErrores(t);
  });

  testWidgets('Estudiante no accede a rutas del docente', (t) async {
    final b = Backend();
    await montar(t, (o) => b.manejar(o, 'Estudiante'), almacen: almacenConSesion('Estudiante'));
    expect(k('inicio_estudiante'), findsOneWidget);
    expect(k('detalle_sesion'), findsNothing);
  });
}

