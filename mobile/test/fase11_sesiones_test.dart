// QA Fase 11 - Lista de sesiones, formularios (sesion y recurrentes), detalle
// de sesion (acciones por estado y errores por codigo) y navegacion por rol.
import 'dart:async';

import 'package:aulacheck/app.dart';
import 'package:aulacheck/core/config/textos.dart';
import 'package:aulacheck/core/config/textos_docente.dart';
import 'package:aulacheck/core/network/codigos_error.dart';
import 'package:aulacheck/core/router/app_router.dart';
import 'package:aulacheck/core/router/rutas.dart';
import 'package:aulacheck/features/auth/domain/modelos_auth.dart';
import 'package:aulacheck/features/auth/presentation/sesion_controller.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';
import 'helpers/backend_fase11.dart';

const pSesiones = 'POST /api/asignaturas/11/sesiones';
const pRecurrentes = 'POST /api/asignaturas/11/sesiones/recurrentes';

Future<void> llenarSesion(WidgetTester t,
    {String titulo = 'Clase QA', String fecha = '20/11/2026', String hora = '10:00',
    String duracion = '90', String tolerancia = '', String porcentaje = ''}) async {
  await escribir(t, k('sesion_titulo'), titulo);
  await escribir(t, k('sesion_fecha'), fecha);
  await escribir(t, k('sesion_hora'), hora);
  await escribir(t, k('sesion_duracion'), duracion);
  await escribir(t, k('sesion_tolerancia'), tolerancia);
  await escribir(t, k('sesion_porcentaje'), porcentaje);
}

Future<void> llenarRecurrentes(WidgetTester t,
    {String inicio = '16/11/2026', String fin = '16/12/2026', List<String> dias = const ['Lunes']}) async {
  await escribir(t, k('rec_titulo'), 'Serie QA');
  await escribir(t, k('rec_fecha_inicio'), inicio);
  await escribir(t, k('rec_fecha_fin'), fin);
  await escribir(t, k('rec_hora'), '19:00');
  await escribir(t, k('rec_duracion'), '60');
  for (final d in dias) {
    await toc(t, 'rec_dia_$d');
  }
}

SesionAutenticada conRol(Rol rol) => SesionAutenticada(SesionGuardada(
    accessToken: 't', expiresAtUtc: ahoraFijo,
    user: UsuarioActual(id: 1, email: 'a@b.c', nombreCompleto: 'A', rol: rol)));

void main() {
  group('lista de sesiones', () {
    testWidgets('filtros envian estado y pagina 1; conteo y paginacion', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b);
      var q = b.consultas['GET /api/sesiones']!;
      expect(q['asignaturaId'], 11);
      expect(q['pagina'], 1);
      expect(q.containsKey('estado'), isFalse);
      expect(find.text(TD.mostrando(1, 2)), findsOneWidget);
      await toc(t, 'cargar_mas');
      expect(b.consultas['GET /api/sesiones']!['pagina'], 2);
      expect(find.text(TD.mostrando(2, 2)), findsOneWidget);
      expect(k('cargar_mas'), findsNothing);
      for (final e in ['Programada', 'EnCurso', 'Finalizada', 'Procesada', 'Cancelada']) {
        await toc(t, 'filtro_$e');
        q = b.consultas['GET /api/sesiones']!;
        expect(q['estado'], e);
        expect(q['pagina'], 1, reason: 'el filtro reinicia la paginacion');
        expect(t.widget<ChoiceChip>(k('filtro_$e')).selected, isTrue);
      }
      expect(k('estado_vacio'), findsOneWidget);
      expect(find.text(TD.sinSesiones), findsOneWidget);
      await toc(t, 'filtro_todas');
      expect(b.consultas['GET /api/sesiones']!.containsKey('estado'), isFalse);
      expect(k('sesion_5'), findsOneWidget);
    });

    testWidgets('error al cargar: Reintentar; error al cargar mas conserva la lista',
        (t) async {
      final b = Backend()..fallos['GET /api/sesiones'] = (o) => resp(500, {});
      await abrirAsignatura(t, b);
      expect(k('estado_error'), findsOneWidget);
      expect(find.text(Textos.errorServidor), findsOneWidget);
      b.fallos.clear();
      await toc(t, 'boton_reintentar');
      expect(k('sesion_5'), findsOneWidget);
      b.fallos['GET /api/sesiones'] = errorDeRed;
      await toc(t, 'cargar_mas');
      expect(find.text(Textos.errorRed), findsOneWidget);
      expect(k('sesion_5'), findsOneWidget);
      expect(k('cargar_mas'), findsOneWidget);
    });

    testWidgets('la fila muestra titulo y chip de estado', (t) async {
      final b = Backend()..estado = 'Finalizada';
      await abrirAsignatura(t, b);
      expect(find.descendant(of: k('sesion_5'), matching: find.text('Finalizada')),
          findsOneWidget);
      expect(find.descendant(of: k('sesion_5'),
          matching: find.text('Clase de prueba con un titulo bastante largo')), findsOneWidget);
    });
  });

  group('formulario de sesion', () {
    testWidgets('validacion local: no envia nada', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b);
      await toc(t, 'fab_nueva_sesion');
      await llenarSesion(t, titulo: '', fecha: '', hora: '', duracion: '14',
          tolerancia: '61', porcentaje: '101');
      await toc(t, 'sesion_guardar');
      for (final m in [TD.vTituloObligatorio, TD.vFechaObligatoria, TD.vHoraObligatoria,
                       TD.vDuracion, TD.vTolerancia, TD.vPorcentaje]) {
        expect(find.text(m), findsOneWidget, reason: m);
      }
      await llenarSesion(t, titulo: 'x' * 151, duracion: '481');
      await toc(t, 'sesion_guardar');
      expect(find.text(TD.vTituloLargo), findsOneWidget);
      expect(find.text(TD.vDuracion), findsOneWidget);
      // Inicio en el pasado respecto del reloj inyectado (13-nov-2026 15:00 UTC).
      await llenarSesion(t, fecha: '01/11/2026');
      await toc(t, 'sesion_guardar');
      expect(find.descendant(of: k('formulario_error'), matching: find.text(TD.vInicioFuturo)),
          findsOneWidget);
      expect(b.conteo[pSesiones], isNull);
    });

    testWidgets('envia instantes UTC con Z y parametros opcionales', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b);
      await toc(t, 'fab_nueva_sesion');
      await llenarSesion(t, titulo: '  Clase QA  ', tolerancia: '5', porcentaje: '80,5');
      await toc(t, 'sesion_guardar');
      expect(k('formulario_sesion'), findsNothing);
      expect(find.text(TD.sesionCreada), findsOneWidget);
      final c = b.cuerpos[pSesiones] as Map;
      expect(c['titulo'], 'Clase QA');
      final ini = c['inicioProgramadoUtc'] as String;
      final fin = c['finProgramadoUtc'] as String;
      expect(ini, endsWith('Z'));
      expect(fin, endsWith('Z'));
      expect(DateTime.parse(ini), DateTime(2026, 11, 20, 10).toUtc());
      expect(DateTime.parse(fin).difference(DateTime.parse(ini)).inMinutes, 90);
      expect(c['toleranciaMinutos'], 5);
      expect(c['porcentajeMinimo'], 80.5);
    });

    final errores = <String, (ResponseBody Function(RequestOptions), String)>{
      'CONFLICTO_HORARIO muestra el detail': (
        (o) => problema(409, 'CONFLICTO_HORARIO', detail: 'Choca con la sesion 9.'),
        'Choca con la sesion 9.'),
      'INICIO_EN_PASADO': (
        (o) => problema(422, 'INICIO_EN_PASADO'),
        mensajePorCodigo('INICIO_EN_PASADO')!),
      'ASIGNATURA_INACTIVA': (
        (o) => problema(409, 'ASIGNATURA_INACTIVA'),
        mensajePorCodigo('ASIGNATURA_INACTIVA')!),
      'OPERACION_CONCURRENTE': (
        (o) => problema(409, 'OPERACION_CONCURRENTE'),
        mensajePorCodigo('OPERACION_CONCURRENTE')!),
      'codigo sin mapeo muestra el detail': (
        (o) => problema(422, 'CODIGO_NUEVO', detail: 'Detalle del servidor X.'),
        'Detalle del servidor X.'),
      '500': ((o) => resp(500, {}), Textos.errorServidor),
    };
    errores.forEach((nombre, caso) {
      testWidgets('error $nombre: mensaje y el formulario sigue abierto', (t) async {
        final b = Backend()..fallos[pSesiones] = caso.$1;
        await abrirAsignatura(t, b);
        await toc(t, 'fab_nueva_sesion');
        await llenarSesion(t);
        await toc(t, 'sesion_guardar');
        expect(find.descendant(of: k('formulario_error'), matching: find.text(caso.$2)),
            findsOneWidget);
        expect(k('formulario_sesion'), findsOneWidget);
        expect(botonHabilitado(t, 'sesion_guardar'), isTrue);
      });
    });

    testWidgets('400 por campo: errores bajo cada campo', (t) async {
      final b = Backend()
        ..fallos[pSesiones] = (o) => resp(400, {
              'errors': {
                'Titulo': ['Titulo rechazado por el servidor.'],
                'FinProgramadoUtc': ['Fin rechazado por el servidor.'],
              }
            });
      await abrirAsignatura(t, b);
      await toc(t, 'fab_nueva_sesion');
      await llenarSesion(t);
      await toc(t, 'sesion_guardar');
      expect(find.text('Titulo rechazado por el servidor.'), findsOneWidget);
      expect(find.text('Fin rechazado por el servidor.'), findsOneWidget);
      expect(find.text(Textos.revisarDatos), findsOneWidget);
    });

    testWidgets('sin doble envio: boton deshabilitado mientras envia', (t) async {
      final b = Backend();
      final pendiente = Completer<ResponseBody>();
      await abrirAsignatura(t, b, manejador: (o) {
        if (o.method == 'POST' && o.path == '/api/asignaturas/11/sesiones') {
          b.conteo[pSesiones] = (b.conteo[pSesiones] ?? 0) + 1;
          return pendiente.future;
        }
        return b.manejar(o, 'Docente');
      });
      await toc(t, 'fab_nueva_sesion');
      await llenarSesion(t);
      await t.ensureVisible(k('sesion_guardar'));
      await t.pumpAndSettle();
      await t.tap(k('sesion_guardar'));
      await t.pump(const Duration(milliseconds: 100));
      expect(botonHabilitado(t, 'sesion_guardar'), isFalse);
      await t.tap(k('sesion_guardar'), warnIfMissed: false);
      await t.pump(const Duration(milliseconds: 100));
      expect(b.conteo[pSesiones], 1);
      pendiente.complete(resp(201, b.sesion));
      await t.pumpAndSettle();
      expect(k('formulario_sesion'), findsNothing);
    });
  });

  group('formulario de recurrentes', () {
    testWidgets('validacion local: dias, rango invertido y rango maximo', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b);
      await toc(t, 'boton_recurrentes');
      expect(k('rec_nota_zona'), findsOneWidget);
      expect(find.text(TD.notaZona), findsOneWidget);
      await llenarRecurrentes(t, dias: const []);
      await toc(t, 'rec_guardar');
      expect(find.text(TD.vDias), findsOneWidget);
      await escribir(t, k('rec_fecha_fin'), '15/11/2026');
      await toc(t, 'rec_guardar');
      expect(find.text(TD.vRangoFechas), findsOneWidget);
      await escribir(t, k('rec_fecha_fin'), '18/05/2027'); // 184 dias
      await toc(t, 'rec_guardar');
      expect(find.text(TD.vRangoMaximo), findsOneWidget);
      await escribir(t, k('rec_titulo'), '');
      await escribir(t, k('rec_duracion'), '10');
      await toc(t, 'rec_guardar');
      expect(find.text(TD.vTituloObligatorio), findsOneWidget);
      expect(find.text(TD.vDuracion), findsOneWidget);
      expect(b.conteo[pRecurrentes], isNull);
    });

    testWidgets('envia fechas ISO, dias ordenados y hora HH:mm', (t) async {
      final b = Backend();
      await abrirAsignatura(t, b);
      await toc(t, 'boton_recurrentes');
      await llenarRecurrentes(t, dias: const ['Viernes', 'Lunes']);
      await toc(t, 'rec_guardar');
      expect(find.text(TD.sesionesCreadas(8)), findsOneWidget);
      final c = b.cuerpos[pRecurrentes] as Map;
      expect(c['fechaInicio'], '2026-11-16');
      expect(c['fechaFin'], '2026-12-16');
      expect(c['diasSemana'], ['Lunes', 'Viernes']);
      expect(c['horaInicio'], '19:00');
      expect(c['duracionMinutos'], 60);
    });

    final errores = <String, (ResponseBody Function(RequestOptions), String)>{
      'LIMITE_RECURRENCIA': (
        (o) => problema(422, 'LIMITE_RECURRENCIA'), mensajePorCodigo('LIMITE_RECURRENCIA')!),
      'CONFLICTO_HORARIO': (
        (o) => problema(409, 'CONFLICTO_HORARIO', detail: 'Choca el 16-nov.'), 'Choca el 16-nov.'),
      'HORA_LOCAL_INVALIDA': (
        (o) => problema(422, 'HORA_LOCAL_INVALIDA'), mensajePorCodigo('HORA_LOCAL_INVALIDA')!),
      '400 sin campo visible': (
        (o) => resp(400, {'errors': {'DiasSemana': ['El rango no genera sesiones.']}}),
        'El rango no genera sesiones.'),
    };
    errores.forEach((nombre, caso) {
      testWidgets('error $nombre', (t) async {
        final b = Backend()..fallos[pRecurrentes] = caso.$1;
        await abrirAsignatura(t, b);
        await toc(t, 'boton_recurrentes');
        await llenarRecurrentes(t);
        await toc(t, 'rec_guardar');
        expect(find.descendant(of: k('formulario_error'), matching: find.text(caso.$2)),
            findsOneWidget);
        expect(k('formulario_recurrentes'), findsOneWidget);
      });
    });
  });

  group('detalle de sesion', () {
    const todas = ['accion_iniciar', 'accion_editar', 'accion_cancelar', 'accion_finalizar',
      'accion_vista_previa', 'accion_procesar', 'accion_ver_asistencia', 'accion_recalcular',
      'sin_acciones'];
    const porEstado = {
      'Programada': ['accion_iniciar', 'accion_editar', 'accion_cancelar'],
      'EnCurso': ['accion_finalizar'],
      'Finalizada': ['accion_vista_previa', 'accion_procesar'],
      'Procesada': ['accion_ver_asistencia', 'accion_recalcular'],
      'Cancelada': ['sin_acciones'],
    };
    porEstado.forEach((estado, visibles) {
      testWidgets('$estado: acciones visibles = $visibles', (t) async {
        final b = Backend()..estado = estado..reunion = true;
        await abrirSesion(t, b);
        for (final a in todas) {
          expect(k(a), visibles.contains(a) ? findsOneWidget : findsNothing, reason: a);
        }
        expect(find.descendant(of: k('sesion_estado'), matching: find.byType(Text)),
            findsWidgets);
        expect(find.descendant(of: k('seccion_reunion'), matching: k('distintivo_simulado')),
            findsOneWidget);
      });
    });

    final errores = <String, (String, String, ResponseBody Function(RequestOptions), String)>{
      'FUERA_DE_VENTANA al iniciar': ('Programada', 'iniciar',
        (o) => problema(422, 'FUERA_DE_VENTANA'), mensajePorCodigo('FUERA_DE_VENTANA')!),
      'DOCENTE_CON_SESION_EN_CURSO al iniciar': ('Programada', 'iniciar',
        (o) => problema(409, 'DOCENTE_CON_SESION_EN_CURSO'),
        mensajePorCodigo('DOCENTE_CON_SESION_EN_CURSO')!),
      'OPERACION_CONCURRENTE al finalizar': ('EnCurso', 'finalizar',
        (o) => problema(409, 'OPERACION_CONCURRENTE'), mensajePorCodigo('OPERACION_CONCURRENTE')!),
      'error de red al iniciar': ('Programada', 'iniciar', errorDeRed, Textos.errorRed),
    };
    errores.forEach((nombre, c) {
      testWidgets('$nombre: dialogo de error y la sesion no cambia', (t) async {
        final b = Backend()..estado = c.$1..reunion = true
          ..fallos['POST /api/sesiones/5/${c.$2}'] = c.$3;
        await abrirSesion(t, b);
        await toc(t, 'accion_${c.$2}');
        expect(k('dialogo_confirmacion'), findsOneWidget);
        await toc(t, 'confirmacion_aceptar');
        expect(find.descendant(of: k('dialogo_error'), matching: find.text(c.$4)),
            findsOneWidget);
        await toc(t, 'dialogo_error_cerrar');
        expect(k('accion_${c.$2}'), findsOneWidget);
        expect(botonHabilitado(t, 'accion_${c.$2}'), isTrue);
      });
    });

    testWidgets('confirmacion cancelada: no llama a la API', (t) async {
      final b = Backend();
      await abrirSesion(t, b);
      await toc(t, 'accion_iniciar');
      await toc(t, 'confirmacion_cancelar');
      expect(b.conteo['POST /api/sesiones/5/iniciar'], isNull);
      expect(k('accion_iniciar'), findsOneWidget);
    });

    testWidgets('cancelar con motivo: envia el motivo y queda sin acciones', (t) async {
      final b = Backend();
      b.fallos['POST /api/sesiones/5/cancelar'] = (o) {
        b.estado = 'Cancelada';
        return resp(200, b.sesion);
      };
      await abrirSesion(t, b);
      await toc(t, 'accion_cancelar');
      expect(k('dialogo_cancelar'), findsOneWidget);
      await toc(t, 'cancelar_descartar');
      expect(b.conteo['POST /api/sesiones/5/cancelar'], isNull);
      await toc(t, 'accion_cancelar');
      await escribir(t, k('cancelar_motivo'), 'Feriado');
      await toc(t, 'cancelar_confirmar');
      expect((b.cuerpos['POST /api/sesiones/5/cancelar'] as Map)['motivo'], 'Feriado');
      expect(k('sin_acciones'), findsOneWidget);
    });

    testWidgets('editar: formulario precargado, PUT y SESION_NO_EDITABLE', (t) async {
      final b = Backend();
      b.fallos['PUT /api/sesiones/5'] =
          (o) => problema(409, 'SESION_NO_EDITABLE', extra: {'estadoActual': 'EnCurso'});
      await abrirSesion(t, b);
      await toc(t, 'accion_editar');
      expect(find.text(TD.editarSesion), findsOneWidget);
      expect(find.text('Clase de prueba con un titulo bastante largo'), findsWidgets);
      await escribir(t, k('sesion_titulo'), 'Editada');
      await toc(t, 'sesion_guardar');
      expect(find.textContaining('Estado actual: EnCurso'), findsOneWidget);
      b.fallos['PUT /api/sesiones/5'] = (o) => resp(200, {...b.sesion, 'titulo': 'Editada'});
      await toc(t, 'sesion_guardar');
      expect(k('formulario_sesion'), findsNothing);
      final c = b.cuerpos['PUT /api/sesiones/5'] as Map;
      expect(c['titulo'], 'Editada');
      expect(c['inicioProgramadoUtc'], endsWith('Z'));
      expect(find.text(TD.sesionActualizada), findsOneWidget);
    });

    testWidgets('parametros personalizados vs. de la asignatura', (t) async {
      final b = Backend()..parametrosPersonalizados = true;
      await abrirSesion(t, b);
      expect(find.descendant(of: k('sesion_parametros_origen'),
          matching: find.textContaining(TD.parametrosPersonalizados), matchRoot: true), findsOneWidget);
    });

    testWidgets('error al cargar el detalle: Reintentar', (t) async {
      final b = Backend()..fallos['GET /api/sesiones/5'] = (o) => resp(503, {});
      await abrirAsignatura(t, b);
      await toc(t, 'sesion_5');
      expect(k('boton_reintentar'), findsWidgets);
      b.fallos.clear();
      await t.tap(k('boton_reintentar').first);
      await t.pumpAndSettle();
      expect(k('accion_iniciar'), findsOneWidget);
    });

    testWidgets('x2.0 oscuro 320x640: detalle, dialogos de cancelar y de error', (t) async {
      final b = Backend()..fallos['POST /api/sesiones/5/iniciar'] =
          (o) => problema(422, 'FUERA_DE_VENTANA');
      await abrirSesion(t, b, escala: 2.0, tema: ThemeMode.dark);
      sinErrores(t);
      await toc(t, 'accion_cancelar');
      sinErrores(t);
      await toc(t, 'cancelar_descartar');
      await toc(t, 'accion_iniciar');
      await toc(t, 'confirmacion_aceptar');
      expect(k('dialogo_error'), findsOneWidget);
      sinErrores(t);
      await toc(t, 'dialogo_error_cerrar');
      await toc(t, 'accion_editar');
      await t.ensureVisible(k('sesion_guardar'));
      await t.pumpAndSettle();
      sinErrores(t);
    });
  });

  group('navegacion por rol', () {
    const nuevas = ['/asignaturas/11', '/sesiones/5', '/sesiones/5/asistencia'];
    for (final r in nuevas) {
      test('Estudiante en /docente$r y /admin$r -> /estudiante', () {
        expect(redirigirPorSesion(conRol(Rol.estudiante), '/docente$r'), Rutas.estudiante);
        expect(redirigirPorSesion(conRol(Rol.estudiante), '/admin$r'), Rutas.estudiante);
        expect(redirigirPorSesion(conRol(Rol.estudiante), '/estudiante$r'), isNull);
      });
      test('Docente en /docente$r se queda; en /admin$r -> /docente', () {
        expect(redirigirPorSesion(conRol(Rol.docente), '/docente$r'), isNull);
        expect(redirigirPorSesion(conRol(Rol.docente), '/admin$r'), Rutas.docente);
      });
      test('Administrador en /admin$r se queda; sin sesion -> login', () {
        expect(redirigirPorSesion(conRol(Rol.administrador), '/admin$r'), isNull);
        expect(redirigirPorSesion(const SesionNoAutenticada(), '/admin$r'), Rutas.login);
      });
    }

    for (final ruta in ['/docente/asignaturas/11', '/docente/sesiones/5',
                        '/admin/asignaturas', '/admin/sesiones/5/asistencia']) {
      testWidgets('Estudiante que navega a $ruta vuelve a su inicio sin llamar a la API',
          (t) async {
        final b = Backend();
        await montar(t, (o) => b.manejar(o, 'Estudiante'),
            almacen: almacenConSesion('Estudiante'));
        final c = ProviderScope.containerOf(t.element(find.byType(AulaCheckApp)));
        c.read(routerProvider).go(ruta);
        await t.pumpAndSettle();
        expect(k('inicio_estudiante'), findsOneWidget);
        expect(k('detalle_sesion'), findsNothing);
        expect(k('detalle_asignatura'), findsNothing);
        expect(b.conteo.keys.where((x) => x.contains('/api/sesiones')), isEmpty);
      });
    }

    testWidgets('Docente que navega a /admin/asignaturas vuelve a su inicio', (t) async {
      final b = Backend();
      await montar(t, (o) => b.manejar(o, 'Docente'), almacen: almacenConSesion('Docente'));
      final c = ProviderScope.containerOf(t.element(find.byType(AulaCheckApp)));
      c.read(routerProvider).go('/admin/asignaturas');
      await t.pumpAndSettle();
      expect(k('inicio_docente'), findsOneWidget);
      expect(k('asignaturas_admin'), findsNothing);
    });

    testWidgets('Administrador entra por tarjeta_asignaturas y vuelve con boton_volver',
        (t) async {
      final b = Backend();
      await abrirAsignatura(t, b, rol: 'Administrador');
      expect(k('detalle_asignatura'), findsOneWidget);
      await toc(t, 'sesion_5');
      expect(k('detalle_sesion'), findsOneWidget);
      await toc(t, 'boton_volver');
      expect(k('detalle_asignatura'), findsOneWidget);
      await toc(t, 'boton_volver');
      expect(k('asignaturas_admin'), findsOneWidget);
    });
  });
}
