// QA Fase 11 - Simulador de Zoom (siempre "Datos simulados"), asistencia,
// dashboard y parametros por rol.
import 'package:aulacheck/core/config/textos.dart';
import 'package:aulacheck/core/config/textos_docente.dart';
import 'package:aulacheck/core/network/codigos_error.dart';
import 'package:aulacheck/core/time/reloj.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';
import 'helpers/backend_fase11.dart';

const pProcesar = 'POST /api/sesiones/5/asistencia/procesar';
const pVincular = 'POST /api/sesiones/5/participantes-no-identificados/inv-1/vincular';

String textosDe(WidgetTester t, String key) => t
    .widgetList<Text>(find.descendant(of: k(key), matching: find.byType(Text), matchRoot: true))
    .map((w) => w.data ?? w.textSpan?.toPlainText() ?? '')
    .join(' | ');

Future<void> abrirAsistencia(WidgetTester t, Backend b, {String rol = 'Docente'}) async {
  await abrirSesion(t, b, rol: rol);
  await toc(t, b.estado == 'Procesada' ? 'accion_ver_asistencia' : 'accion_vista_previa');
  expect(k('asistencia'), findsOneWidget);
}

void main() {
  group('reunion y simulador', () {
    testWidgets('sin reunion: crear; Programada no habilita el simulador', (t) async {
      final b = Backend();
      await abrirSesion(t, b);
      expect(k('reunion_sin'), findsOneWidget);
      expect(find.descendant(of: k('seccion_reunion'), matching: k('distintivo_simulado')),
          findsOneWidget);
      await toc(t, 'reunion_crear');
      expect(find.text(TD.reunionCreada), findsOneWidget);
      final datos = textosDe(t, 'reunion_datos');
      expect(datos, contains('ZoomSimulator'));
      expect(datos, contains('SIM-ZOOM-S5-0a1b2c3d'));
      expect(k('simulador_no_disponible'), findsOneWidget);
      expect(k('simulador_escenario'), findsNothing);
      expect(k('simulador_aleatorio'), findsNothing);
    });

    testWidgets('REUNION_EXISTENTE al crear: aviso', (t) async {
      final b = Backend()
        ..fallos['POST /api/sesiones/5/reunion'] = (o) => problema(409, 'REUNION_EXISTENTE');
      await abrirSesion(t, b);
      await toc(t, 'reunion_crear');
      expect(find.text(mensajePorCodigo('REUNION_EXISTENTE')!), findsOneWidget);
    });

    for (final estado in ['EnCurso', 'Finalizada']) {
      testWidgets('$estado con reunion: escenario (modo Escalado) y resultado', (t) async {
        final b = Backend()..estado = estado..reunion = true;
        await abrirSesion(t, b);
        await toc(t, 'simulador_escenario');
        expect(k('dialogo_escenarios'), findsOneWidget);
        expect(find.text('Todos entran al inicio y salen al final'), findsOneWidget);
        await toc(t, 'escenario_asistencia-normal');
        const p = 'POST /api/sesiones/5/simulador/zoom/escenarios/asistencia-normal';
        expect((b.cuerpos[p] as Map)['modo'], 'Escalado');
        final r = textosDe(t, 'resultado_ingesta');
        for (final n in ['6', '0', '1', 'SALIDA_SIN_ENTRADA: 1']) {
          expect(r, contains(n));
        }
        await toc(t, 'resultado_cerrar');
        expect(k('resultado_ingesta'), findsNothing);
      });
    }

    testWidgets('aleatorio: validacion de rangos y cuerpo enviado', (t) async {
      final b = Backend()..estado = 'EnCurso'..reunion = true;
      await abrirSesion(t, b);
      await toc(t, 'simulador_aleatorio');
      await escribir(t, k('aleatorio_participantes'), '0');
      await escribir(t, k('aleatorio_no_identificados'), '51');
      await escribir(t, k('aleatorio_reconexiones'), '6');
      await toc(t, 'aleatorio_generar');
      for (final m in [TD.vParticipantes, TD.vNoIdentificados, TD.vReconexiones]) {
        expect(find.text(m), findsOneWidget);
      }
      const p = 'POST /api/sesiones/5/simulador/zoom/aleatorio';
      expect(b.conteo[p], isNull);
      await escribir(t, k('aleatorio_semilla'), '42');
      await escribir(t, k('aleatorio_participantes'), '20');
      await escribir(t, k('aleatorio_no_identificados'), '10');
      await escribir(t, k('aleatorio_reconexiones'), '2');
      await toc(t, 'aleatorio_generar');
      expect(k('resultado_ingesta'), findsOneWidget);
      final c = b.cuerpos[p] as Map;
      expect(c['semilla'], 42);
      expect(c['participantes'], 20);
      expect(c.values, containsAll([10, 2]));
    });

    final errSim = {
      'ERROR_SIMULADOR': 502, 'CONTEXTO_INVALIDO': 422, 'LIMITE_EVENTOS': 422,
      'SESION_NO_ACTIVA': 409,
    };
    errSim.forEach((codigo, status) {
      testWidgets('escenario con $codigo: aviso y sin resultado', (t) async {
        final b = Backend()..estado = 'EnCurso'..reunion = true
          ..fallos['POST /api/sesiones/5/simulador/zoom/escenarios/asistencia-normal'] =
              (o) => problema(status, codigo);
        await abrirSesion(t, b);
        await toc(t, 'simulador_escenario');
        await toc(t, 'escenario_asistencia-normal');
        expect(find.text(mensajePorCodigo(codigo)!), findsOneWidget);
        expect(k('resultado_ingesta'), findsNothing);
      });
    });

    testWidgets('error al cargar escenarios: Reintentar dentro del dialogo', (t) async {
      final b = Backend()..estado = 'EnCurso'..reunion = true
        ..fallos['GET /api/simulador/zoom/escenarios'] = (o) => resp(500, {});
      await abrirSesion(t, b);
      await toc(t, 'simulador_escenario');
      expect(k('error_escenarios'), findsOneWidget);
    });

    for (final codigo in [CodigosError.participanteYaIdentificado,
                          CodigosError.estudianteNoMatriculado]) {
      testWidgets('vincular con $codigo: aviso y refresco', (t) async {
        final b = Backend()..estado = 'EnCurso'..reunion = true
          ..fallos[pVincular] = (o) => problema(codigo.startsWith('PART') ? 409 : 422, codigo);
        await abrirSesion(t, b);
        await toc(t, 'seccion_no_identificados');
        expect(textosDe(t, 'no_identificado_inv-1'), contains('Invitado Uno'));
        await toc(t, 'vincular_inv-1');
        expect(k('dialogo_vincular'), findsOneWidget);
        expect(b.consultas['GET /api/asignaturas/11/matriculas']!['estado'], 'Activa');
        await toc(t, 'vincular_estudiante_7');
        expect(find.text(mensajePorCodigo(codigo)!), findsOneWidget);
        expect((b.cuerpos[pVincular] as Map)['estudianteId'], 7);
        expect(find.text(TD.participanteVinculado), findsNothing);
      });
    }

    testWidgets('secciones vacias: participaciones, no identificados y linea de tiempo',
        (t) async {
      final b = Backend()..estado = 'EnCurso'..reunion = true..vinculado = true;
      b.fallos['GET /api/sesiones/5/participaciones'] = (o) => resp(200, []);
      b.fallos['GET /api/sesiones/5/linea-tiempo'] = (o) => resp(200, []);
      await abrirSesion(t, b);
      await toc(t, 'seccion_participaciones');
      expect(find.text(TD.sinParticipaciones), findsOneWidget);
      await toc(t, 'seccion_no_identificados');
      expect(find.text(TD.sinNoIdentificados), findsOneWidget);
      await toc(t, 'seccion_linea_tiempo');
      expect(find.text(TD.sinEventos), findsOneWidget);
    });

    testWidgets('participaciones: intervalos en hora local, reconexiones y minutos',
        (t) async {
      final b = Backend()..estado = 'EnCurso'..reunion = true;
      await abrirSesion(t, b);
      await toc(t, 'seccion_participaciones');
      final p = textosDe(t, 'participacion_7');
      expect(p, contains('Estudiante De Prueba'));
      expect(p, contains(formatearHora(DateTime.utc(2026, 11, 13, 16, 5))));
      expect(p, contains(formatearHora(DateTime.utc(2026, 11, 13, 16, 30))));
      expect(p, contains('30,5'));
      await toc(t, 'seccion_linea_tiempo');
      final e = textosDe(t, 'evento_1');
      expect(e, contains('Rechazado'));
      expect(e, contains('FUERA_DE_HORARIO'));
    });
  });

  group('asistencia', () {
    testWidgets('vista previa: advertencia, resumen, fila y sin ajuste', (t) async {
      final b = Backend()..estado = 'Finalizada'..reunion = true;
      await abrirAsistencia(t, b);
      expect(k('vista_previa'), findsOneWidget);
      expect(find.descendant(of: k('advertencia_margen'),
          matching: find.text(TD.advertenciaMargen)), findsOneWidget);
      expect(k('asistencia_resumen'), findsOneWidget);
      expect(textosDe(t, 'asistencia_7'), contains('Ausente'));
      expect(textosDe(t, 'explicacion_7'), contains('Conexion del 34,27 % (minimo 75 %)'));
      expect(k('ajustar_7'), findsNothing);
      expect(k('historial_7'), findsNothing);
    });

    testWidgets('vista previa sin advertencias no muestra el aviso de margen', (t) async {
      final b = Backend()..estado = 'Finalizada'..reunion = true;
      b.fallos['GET /api/sesiones/5/asistencia/vista-previa'] =
          (o) => resp(200, {'resumen': b.resumen, 'filas': [b.fila()], 'advertencias': []});
      await abrirAsistencia(t, b);
      expect(k('advertencia_margen'), findsNothing);
      expect(k('asistencia_procesar'), findsOneWidget);
    });

    testWidgets('MARGEN_EVENTOS_PENDIENTE: muestra desde cuando en hora local', (t) async {
      final b = Backend()..estado = 'Finalizada'..reunion = true;
      await abrirSesion(t, b);
      await toc(t, 'accion_procesar');
      await toc(t, 'confirmacion_aceptar');
      final esperado = 'Disponible desde: '
          '${formatearFechaHora(DateTime.utc(2026, 11, 13, 17, 45))}';
      expect(find.descendant(of: k('dialogo_error'), matching: find.textContaining(esperado)),
          findsOneWidget);
      await toc(t, 'dialogo_error_cerrar');
      expect(k('accion_procesar'), findsOneWidget);
      expect((b.cuerpos[pProcesar] as Map)['confirmarSesionCorta'], isNot(true));
    });

    testWidgets('Docente con sesion corta: mensaje y no reenvia', (t) async {
      final b = Backend()..estado = 'Finalizada'..reunion = true..procesarIntentos = 1;
      await abrirSesion(t, b);
      await toc(t, 'accion_procesar');
      await toc(t, 'confirmacion_aceptar');
      expect(find.text(mensajePorCodigo(CodigosError.sesionCortaAdministrador)!),
          findsOneWidget);
      expect(b.conteo[pProcesar], 1);
      await toc(t, 'dialogo_error_cerrar');
      expect(k('accion_procesar'), findsOneWidget);
    });

    testWidgets('Administrador: rechaza la confirmacion de sesion corta -> no reenvia',
        (t) async {
      final b = Backend()..estado = 'Finalizada'..reunion = true..procesarIntentos = 1;
      await abrirSesion(t, b, rol: 'Administrador');
      await toc(t, 'accion_procesar');
      await toc(t, 'confirmacion_aceptar');
      expect(find.text(TD.sesionCortaConfirmar), findsOneWidget);
      await toc(t, 'confirmacion_cancelar');
      expect(b.conteo[pProcesar], 1);
      expect(b.estado, 'Finalizada');
      expect(k('accion_procesar'), findsOneWidget);
    });

    testWidgets('Administrador: confirma la sesion corta -> reenvia con la marca',
        (t) async {
      final b = Backend()..estado = 'Finalizada'..reunion = true..procesarIntentos = 1;
      await abrirSesion(t, b, rol: 'Administrador');
      await toc(t, 'accion_procesar');
      await toc(t, 'confirmacion_aceptar');
      await toc(t, 'confirmacion_aceptar');
      expect(b.conteo[pProcesar], 2);
      expect((b.cuerpos[pProcesar] as Map)['confirmarSesionCorta'], true);
      expect(find.text(TD.asistenciaProcesada), findsOneWidget);
      expect(k('accion_ver_asistencia'), findsOneWidget);
    });

    testWidgets('procesar con TRANSICION_NO_PERMITIDA: refresca al estado real', (t) async {
      final b = Backend()..estado = 'Finalizada'..reunion = true;
      b.fallos[pProcesar] = (o) {
        b.estado = 'Procesada';
        return problema(409, 'TRANSICION_NO_PERMITIDA', extra: {'estadoActual': 'Procesada'});
      };
      await abrirSesion(t, b);
      await toc(t, 'accion_procesar');
      await toc(t, 'confirmacion_aceptar');
      expect(find.textContaining('Estado actual: Procesada'), findsOneWidget);
      await toc(t, 'dialogo_error_cerrar');
      expect(k('accion_ver_asistencia'), findsOneWidget);
    });

    testWidgets('lista procesada: estado, %, minutos, reconexiones y explicacion',
        (t) async {
      final b = Backend()..estado = 'Procesada'..reunion = true;
      await abrirAsistencia(t, b);
      expect(k('asistencia_procesada'), findsOneWidget);
      final f = textosDe(t, 'asistencia_7');
      for (final x in ['Estudiante De Prueba Con Nombre Largo', '20261001', 'Ausente',
                       '34,27', '30,5', '2']) {
        expect(f, contains(x), reason: x);
      }
      expect(k('explicacion_7'), findsOneWidget);
      expect(k('ajuste_manual_7'), findsNothing);
      expect(k('ajustar_7'), findsOneWidget);
    });

    testWidgets('ajuste: estado y motivo obligatorios; ESTADO_SIN_CAMBIO; exito',
        (t) async {
      final b = Backend()..estado = 'Procesada'..reunion = true;
      const p = 'PATCH /api/sesiones/5/asistencia/7';
      await abrirAsistencia(t, b);
      await toc(t, 'ajustar_7');
      await toc(t, 'ajuste_guardar');
      expect(find.descendant(of: k('dialogo_ajuste'),
          matching: find.text(TD.vEstadoObligatorio)), findsOneWidget);
      await toc(t, 'ajuste_estado_Justificado');
      await toc(t, 'ajuste_guardar');
      expect(find.text(TD.vMotivoObligatorio), findsOneWidget);
      await escribir(t, k('ajuste_motivo'), '   ');
      await toc(t, 'ajuste_guardar');
      expect(b.conteo[p], isNull, reason: 'motivo en blanco no se envia');
      await toc(t, 'ajuste_estado_Ausente');
      await escribir(t, k('ajuste_motivo'), '  Constancia medica  ');
      await toc(t, 'ajuste_guardar');
      expect(find.text(mensajePorCodigo(CodigosError.estadoSinCambio)!), findsOneWidget);
      expect(k('dialogo_ajuste'), findsOneWidget);
      await toc(t, 'ajuste_estado_Justificado');
      await toc(t, 'ajuste_guardar');
      expect(k('dialogo_ajuste'), findsNothing);
      final c = b.cuerpos[p] as Map;
      expect(c['estado'], 'Justificado');
      expect(c['motivo'], 'Constancia medica');
      expect(k('ajuste_manual_7'), findsOneWidget);
      expect(textosDe(t, 'asistencia_7'), contains('Justificado'));
    });

    testWidgets('ajuste cancelado no llama a la API', (t) async {
      final b = Backend()..estado = 'Procesada'..reunion = true;
      await abrirAsistencia(t, b);
      await toc(t, 'ajustar_7');
      await toc(t, 'ajuste_cancelar');
      expect(b.conteo['PATCH /api/sesiones/5/asistencia/7'], isNull);
    });

    testWidgets('historial de ajustes: con datos y vacio', (t) async {
      final b = Backend()..estado = 'Procesada'..reunion = true..ajustado = true;
      await abrirAsistencia(t, b);
      await toc(t, 'historial_7');
      final h = textosDe(t, 'ajuste_1');
      for (final x in ['Ausente', 'Justificado', 'Constancia medica', 'Ana Demo']) {
        expect(h, contains(x));
      }
      await toc(t, 'historial_cerrar');
      b.fallos['GET /api/sesiones/5/asistencia/7/ajustes'] = (o) => resp(200, []);
      await toc(t, 'historial_7');
      expect(find.text(TD.sinAjustes), findsOneWidget);
    });

    testWidgets('recalcular: resumen de cambios; sin cambios; error', (t) async {
      final b = Backend()..estado = 'Procesada'..reunion = true;
      const p = 'POST /api/sesiones/5/asistencia/recalcular';
      await abrirAsistencia(t, b);
      await toc(t, 'asistencia_recalcular');
      await toc(t, 'confirmacion_cancelar');
      expect(b.conteo[p], isNull);
      await toc(t, 'asistencia_recalcular');
      await toc(t, 'confirmacion_aceptar');
      final r = textosDe(t, 'resultado_recalculo');
      expect(r, contains('Estudiante De Prueba Con Nombre Largo: Ausente → Tarde'));
      await toc(t, 'resultado_cerrar');
      b.fallos[p] = (o) => resp(200, {'totales': {}, 'nuevas': 0, 'actualizadas': 0,
        'sinCambios': 1, 'manualesConservadas': 0, 'cambiosDeEstado': []});
      await toc(t, 'asistencia_recalcular');
      await toc(t, 'confirmacion_aceptar');
      expect(find.text(TD.sinCambiosEstado), findsOneWidget);
      await toc(t, 'resultado_cerrar');
      b.fallos[p] = (o) => problema(409, 'OPERACION_CONCURRENTE');
      await toc(t, 'asistencia_recalcular');
      await toc(t, 'confirmacion_aceptar');
      expect(find.descendant(of: k('dialogo_error'),
          matching: find.text(mensajePorCodigo('OPERACION_CONCURRENTE')!)), findsOneWidget);
    });

    testWidgets('error al cargar la asistencia: Reintentar', (t) async {
      final b = Backend()..estado = 'Procesada'..reunion = true
        ..fallos['GET /api/sesiones/5/asistencia'] = (o) => resp(500, {});
      await abrirSesion(t, b);
      await toc(t, 'accion_ver_asistencia');
      expect(find.text(Textos.errorServidor), findsWidgets);
      expect(k('boton_reintentar'), findsWidgets);
    });
  });

  group('dashboard', () {
    testWidgets('con datos: tarjetas, barras, dona, leyenda textual y en riesgo',
        (t) async {
      final h = t.ensureSemantics();
      final b = Backend()..reporteConDatos = true;
      await abrirAsignatura(t, b);
      await toc(t, 'tab_dashboard');
      expect(textosDe(t, 'dash_sesiones'), contains('9'));
      expect(textosDe(t, 'dash_asistencia'), contains('65 %'));
      expect(textosDe(t, 'dash_riesgo'), contains('1'));
      expect(k('dash_barras'), findsOneWidget);
      await t.ensureVisible(k('dash_leyenda'));
      await t.pumpAndSettle();
      expect(k('dash_dona'), findsOneWidget);
      final leyenda = textosDe(t, 'dash_leyenda');
      for (final x in ['Presente', 'Tarde', 'Ausente', 'Justificado', '10', '3', '5', '2']) {
        expect(leyenda, contains(x), reason: x);
      }
      expect(find.bySemanticsLabel(RegExp('Presente: 10')), findsOneWidget);
      expect(find.bySemanticsLabel(RegExp(RegExp.escape(TD.distribucion))), findsWidgets);
      await t.ensureVisible(k('dash_barras'));
      await t.pumpAndSettle();
      expect(find.bySemanticsLabel(RegExp(RegExp.escape(TD.asistenciaPorSesion))),
          findsWidgets);
      await t.ensureVisible(k('riesgo_7'));
      await t.pumpAndSettle();
      final r = textosDe(t, 'riesgo_7');
      expect(r, contains('Estudiante De Prueba Con Nombre Largo'));
      expect(r, contains('40 %'));
      expect(k('dash_sin_riesgo'), findsNothing);
      sinErrores(t);
      h.dispose();
    });

    testWidgets('vacio: mensaje claro y sin graficos', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b);
      await toc(t, 'tab_dashboard');
      expect(find.descendant(of: k('dashboard'), matching: k('estado_vacio')), findsOneWidget);
      expect(find.text(TD.sinProcesadas), findsOneWidget);
      expect(k('dash_barras'), findsNothing);
      expect(k('dash_dona'), findsNothing);
    });

    testWidgets('con datos y sin estudiantes en riesgo', (t) async {
      final b = Backend()..reporteConDatos = true;
      b.fallos['GET /api/asignaturas/11/reportes/asistencia'] = (o) => resp(200, {
        'umbralRiesgo': 80,
        'sesiones': [{'sesionId': 1, 'titulo': 'S1', 'inicioRealUtc': '2026-11-10T16:00:00Z',
                      'porcentajeAsistencia': 100.0}],
        'estudiantes': [{'estudianteId': 7, 'numeroCuenta': '1', 'nombreCompleto': 'E',
                         'porcentajeAsistencia': 100.0, 'enRiesgo': false}],
        'totales': {'sesiones': 1, 'registros': 1, 'presentes': 1, 'tardes': 0, 'ausentes': 0,
                    'justificados': 0, 'porcentajeAsistencia': 100.0, 'estudiantesEnRiesgo': 0},
      });
      await abrirAsignatura(t, b);
      await toc(t, 'tab_dashboard');
      await t.ensureVisible(k('dash_sin_riesgo'));
      await t.pumpAndSettle();
      expect(find.text(TD.sinRiesgo), findsOneWidget);
      expect(k('riesgo_7'), findsNothing);
      sinErrores(t);
    });

    testWidgets('error y Reintentar', (t) async {
      final b = Backend()
        ..fallos['GET /api/asignaturas/11/reportes/asistencia'] = errorDeRed;
      await abrirAsignatura(t, b);
      await toc(t, 'tab_dashboard');
      expect(find.text(Textos.errorRed), findsOneWidget);
      b.fallos.clear();
      await t.tap(find.descendant(of: k('dashboard'), matching: k('boton_reintentar')));
      await t.pumpAndSettle();
      expect(find.text(TD.sinProcesadas), findsOneWidget);
    });

    testWidgets('x2.0 oscuro 320x640 con datos: sin desbordes', (t) async {
      final b = Backend()..reporteConDatos = true;
      await abrirAsignatura(t, b, escala: 2.0, tema: ThemeMode.dark);
      await toc(t, 'tab_dashboard');
      sinErrores(t);
      for (final x in ['dash_barras', 'dash_leyenda', 'riesgo_7']) {
        await t.ensureVisible(k(x));
        await t.pumpAndSettle();
        sinErrores(t);
      }
    });
  });

  group('parametros', () {
    const p = 'PUT /api/asignaturas/11/parametros-asistencia';
    testWidgets('Docente: solo lectura', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b);
      await toc(t, 'tab_parametros');
      expect(textosDe(t, 'parametros_tolerancia_valor'), contains('10'));
      expect(textosDe(t, 'parametros_porcentaje_valor'), contains('75'));
      expect(find.descendant(of: k('parametros'), matching: find.text(TD.soloLectura)),
          findsOneWidget);
      expect(k('parametros_guardar'), findsNothing);
      expect(find.descendant(of: k('parametros'), matching: find.byType(TextField)),
          findsNothing);
    });

    testWidgets('Administrador: valida, guarda y muestra errores del servidor', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b, rol: 'Administrador');
      await toc(t, 'tab_parametros');
      expect(k('parametros_solo_lectura'), findsNothing);
      await escribir(t, k('parametros_tolerancia'), '61');
      await escribir(t, k('parametros_porcentaje'), '100,5');
      await toc(t, 'parametros_guardar');
      expect(find.text(TD.vTolerancia), findsOneWidget);
      expect(find.text(TD.vPorcentaje), findsOneWidget);
      expect(b.conteo[p], isNull);
      await escribir(t, k('parametros_tolerancia'), '15');
      await escribir(t, k('parametros_porcentaje'), '82,5');
      b.fallos[p] = (o) => resp(500, {});
      await toc(t, 'parametros_guardar');
      expect(find.text(Textos.errorServidor), findsOneWidget);
      b.fallos[p] = (o) => resp(200, o.data);
      await toc(t, 'parametros_guardar');
      expect(find.text(TD.parametrosGuardados), findsOneWidget);
      final c = b.cuerpos[p] as Map;
      expect(c['toleranciaMinutosPredeterminada'], 15);
      expect(c['porcentajeMinimoPredeterminado'], 82.5);
    });
  });
}
