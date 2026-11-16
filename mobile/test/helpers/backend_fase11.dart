// QA Fase 11 - Backend falso con estado (sesion 5 de la asignatura 11) para el
// adaptador Dio. Basado en la prueba temporal de flutter-dev.
// `fallos['METODO /ruta']` tiene prioridad y permite inyectar errores.
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'app_de_prueba.dart';

/// ProblemDetails con `codigo` y extensiones.
ResponseBody problema(int status, String codigo,
        {String detail = 'detalle del servidor', Map<String, Object?> extra = const {}}) =>
    resp(status, {'title': 'Error', 'status': status, 'detail': detail, 'codigo': codigo, ...extra});

class Backend {
  String estado = 'Programada';
  bool reunion = false;
  bool vinculado = false;
  bool ajustado = false;
  int procesarIntentos = 0;
  final cuerpos = <String, Object?>{};
  final consultas = <String, Map<String, dynamic>>{};
  final conteo = <String, int>{};
  final fallos = <String, ResponseBody Function(RequestOptions o)>{};
  bool parametrosPersonalizados = false;
  bool reporteConDatos = false;

  Map<String, dynamic> get sesion => {
    'id': 5,
    'asignatura': {'id': 11, 'codigo': 'PM1', 'nombre': 'Programacion Movil I', 'seccion': 'A', 'periodo': '2026-III'},
    'titulo': 'Clase de prueba con un titulo bastante largo',
    'inicioProgramadoUtc': '2026-11-13T16:00:00Z',
    'finProgramadoUtc': '2026-11-13T17:40:00Z',
    'inicioRealUtc': estado == 'Programada' ? null : '2026-11-13T16:01:00Z',
    'finRealUtc': (estado == 'Finalizada' || estado == 'Procesada') ? '2026-11-13T17:30:00Z' : null,
    'estado': estado,
    'toleranciaMinutos': 10,
    'porcentajeMinimo': 75.0,
    'parametrosPersonalizados': parametrosPersonalizados,
    'serieId': null,
  };

  Map<String, dynamic> fila() => {
    'estudianteId': 7, 'numeroCuenta': '20261001', 'nombreCompleto': 'Estudiante De Prueba Con Nombre Largo',
    'estado': ajustado ? 'Justificado' : 'Ausente', 'primeraEntradaUtc': null, 'ultimaSalidaUtc': null,
    'minutosConectado': 30.5, 'porcentajeConexion': 34.27, 'numeroReconexiones': 2,
    'esAjusteManual': ajustado, 'calculadoEnUtc': '2026-11-13T18:00:00Z',
    'explicacion': {'codigo': 'PORCENTAJE_INSUFICIENTE', 'texto': 'Conexion del 34,27 % (minimo 75 %)'},
  };

  Map<String, dynamic> get resumen => {
    'sesionId': 5, 'estadoSesion': estado, 'duracionRealMinutos': 89.0, 'toleranciaMinutos': 10,
    'porcentajeMinimo': 75.0, 'total': 1, 'presentes': 0, 'tardes': 0, 'ausentes': ajustado ? 0 : 1,
    'justificados': ajustado ? 1 : 0, 'porcentajeAsistencia': 0, 'porcentajeAsistenciaConJustificados': ajustado ? 100 : 0,
  };

  final ingesta = {
    'sesionId': 5, 'reunionId': 1, 'recibidos': 6, 'nuevos': 6, 'duplicados': 0, 'aceptados': 5, 'rechazados': 1,
    'anomalias': [{'codigo': 'SALIDA_SIN_ENTRADA', 'idParticipante': 'p9', 'ocurridoEnUtc': '2026-11-13T16:10:00Z'}],
    'participaciones': {'creadas': 2, 'actualizadas': 0, 'eliminadas': 0, 'sinCambios': 0},
    'noIdentificados': 1, 'participantesOmitidos': 0,
  };

  ResponseBody manejar(RequestOptions o, String rol) {
    final clave = '${o.method} ${o.path}';
    cuerpos[clave] = o.data;
    consultas[clave] = o.queryParameters;
    conteo[clave] = (conteo[clave] ?? 0) + 1;
    final fallo = fallos[clave];
    if (fallo != null) return fallo(o);
    final p = o.path;
    final m = o.method;
    if (p == '/api/asignaturas' && m == 'GET') {
      return resp(200, {'items': [{'id': 11, 'codigo': 'PM1', 'nombre': 'Programacion Movil I', 'seccion': 'A', 'periodo': '2026-III', 'activa': true,
        'docente': {'id': 3, 'nombreCompleto': 'Docente Demo', 'codigoEmpleado': 'E1'}, 'estudiantesMatriculados': 30}], 'total': 1, 'pagina': 1, 'tamano': 100});
    }
    if (p == '/api/asignaturas/11') {
      return resp(200, {'id': 11, 'codigo': 'PM1', 'nombre': 'Programacion Movil I', 'seccion': 'A', 'periodo': '2026-III', 'activa': true, 'estudiantesMatriculados': 30});
    }
    if (p == '/api/sesiones' && m == 'GET') {
      final pag = o.queryParameters['pagina'];
      final filtro = o.queryParameters['estado'];
      if (filtro == 'Cancelada') return resp(200, {'items': [], 'total': 0, 'pagina': 1, 'tamano': 20});
      return resp(200, {'items': [pag == 2 ? {...sesion, 'id': 6, 'titulo': 'Otra'} : sesion], 'total': 2, 'pagina': pag, 'tamano': 20});
    }
    if (p == '/api/asignaturas/11/sesiones' && m == 'POST') {
      final d = o.data as Map;
      if (d['titulo'] == 'choque') {
        return resp(409, {'detail': 'Choca con la sesion 5 (16:00-17:40).', 'codigo': 'CONFLICTO_HORARIO'});
      }
      return resp(201, sesion);
    }
    if (p == '/api/asignaturas/11/sesiones/recurrentes') return resp(201, {'serieId': 'x', 'total': 8, 'sesiones': []});
    if (p == '/api/sesiones/5' && m == 'GET') return resp(200, sesion);
    if (p == '/api/sesiones/5/iniciar') { estado = 'EnCurso'; return resp(200, sesion); }
    if (p == '/api/sesiones/5/finalizar') {
      if (estado != 'EnCurso') return resp(409, {'detail': 'x', 'codigo': 'TRANSICION_NO_PERMITIDA', 'estadoActual': estado});
      estado = 'Finalizada'; return resp(200, sesion);
    }
    if (p == '/api/sesiones/5/auditoria') {
      return resp(200, [{'id': 1, 'sesionId': 5, 'accion': 'Creada', 'usuario': {'id': 1, 'nombreCompleto': 'Ana Demo', 'rol': rol}, 'fechaUtc': '2026-11-13T10:00:00Z', 'detalle': {}}]);
    }
    if (p == '/api/sesiones/5/reunion') {
      if (m == 'POST') { reunion = true; }
      if (!reunion) return resp(404, {'detail': 'La reunion no existe.'});
      return resp(m == 'POST' ? 201 : 200, {'id': 1, 'sesionId': 5, 'proveedor': 'ZoomSimulator', 'idReunionExterna': 'SIM-ZOOM-S5-0a1b2c3d', 'creadaEnUtc': '2026-11-13T15:00:00Z', 'eventos': 0, 'simulada': true});
    }
    if (p == '/api/simulador/zoom/escenarios') {
      return resp(200, [{'nombre': 'asistencia-normal', 'descripcion': 'Todos entran al inicio y salen al final', 'duracionNominalMinutos': 90, 'participantes': 5, 'eventos': 10},
        {'nombre': 'no-identificados', 'descripcion': 'Participantes con correo desconocido o sin correo', 'duracionNominalMinutos': 90, 'participantes': 5, 'eventos': 10}]);
    }
    if (p.startsWith('/api/sesiones/5/simulador/zoom/')) return resp(200, ingesta);
    if (p == '/api/sesiones/5/participaciones') {
      return resp(200, [{'estudianteId': 7, 'numeroCuenta': '20261001', 'nombreCompleto': 'Estudiante De Prueba', 'intervalos': [
        {'id': 1, 'entradaUtc': '2026-11-13T16:05:00Z', 'salidaUtc': '2026-11-13T16:30:00Z'}, {'id': 2, 'entradaUtc': '2026-11-13T16:40:00Z', 'salidaUtc': null}],
        'reconexiones': 1, 'minutosConectadoBruto': 30.5}]);
    }
    if (p == '/api/sesiones/5/participantes-no-identificados') {
      return resp(200, vinculado ? [] : [{'idParticipanteExterno': 'inv-1', 'nombreMostrado': 'Invitado Uno', 'email': 'x@invitado.zoom.test', 'eventos': 2, 'primerEventoUtc': '2026-11-13T16:05:00Z'}]);
    }
    if (p == '/api/sesiones/5/participantes-no-identificados/inv-1/vincular') { vinculado = true; return resp(200, ingesta); }
    if (p == '/api/asignaturas/11/matriculas') {
      return resp(200, [{'asignaturaId': 11, 'estudianteId': 7, 'numeroCuenta': '20261001', 'nombreCompleto': 'Estudiante De Prueba', 'emailInstitucional': 'e@uth.test', 'estado': 'Activa', 'fechaMatriculaUtc': '2026-01-01T00:00:00Z'}]);
    }
    if (p == '/api/sesiones/5/linea-tiempo') {
      return resp(200, [{'id': 1, 'ocurridoEnUtc': '2026-11-13T16:05:00Z', 'recibidoEnUtc': '2026-11-13T16:05:01Z', 'tipo': 'Ingreso', 'idParticipanteExterno': 'inv-1', 'nombreMostrado': 'Invitado Uno', 'estudianteId': null, 'resultado': 'Rechazado', 'anomalia': 'FUERA_DE_HORARIO'}]);
    }
    if (p == '/api/sesiones/5/asistencia/vista-previa') return resp(200, {'resumen': resumen, 'filas': [fila()], 'advertencias': ['MARGEN_EVENTOS_PENDIENTE']});
    if (p == '/api/sesiones/5/asistencia/procesar') {
      procesarIntentos++;
      if (procesarIntentos == 1) return resp(422, {'detail': 'x', 'codigo': 'MARGEN_EVENTOS_PENDIENTE', 'disponibleDesdeUtc': '2026-11-13T17:45:00Z'});
      if (procesarIntentos == 2) return resp(422, {'detail': 'x', 'codigo': rol == 'Administrador' ? 'SESION_CORTA_REQUIERE_CONFIRMACION' : 'SESION_CORTA_REQUIERE_ADMINISTRADOR'});
      estado = 'Procesada';
      return resp(200, {'resumen': resumen, 'filas': [fila()]});
    }
    if (p == '/api/sesiones/5/asistencia' && m == 'GET') return resp(200, [fila()]);
    if (p == '/api/sesiones/5/asistencia/resumen') return resp(200, resumen);
    if (p == '/api/sesiones/5/asistencia/7' && m == 'PATCH') {
      if ((o.data as Map)['estado'] == 'Ausente') return resp(422, {'detail': 'x', 'codigo': 'ESTADO_SIN_CAMBIO'});
      ajustado = true; return resp(200, fila());
    }
    if (p == '/api/sesiones/5/asistencia/7/ajustes') {
      return resp(200, [{'id': 1, 'estadoAnterior': 'Ausente', 'estadoNuevo': 'Justificado', 'motivo': 'Constancia medica', 'usuario': {'id': 1, 'nombreCompleto': 'Ana Demo', 'rol': rol}, 'fechaUtc': '2026-11-13T18:10:00Z'}]);
    }
    if (p == '/api/sesiones/5/asistencia/recalcular') {
      return resp(200, {'totales': {}, 'nuevas': 0, 'actualizadas': 1, 'sinCambios': 0, 'manualesConservadas': 1, 'cambiosDeEstado': [{'estudianteId': 7, 'anterior': 'Ausente', 'nuevo': 'Tarde'}]});
    }
    if (p == '/api/asignaturas/11/reportes/asistencia') {
      if (estado != 'Procesada' && !reporteConDatos) return resp(200, {'umbralRiesgo': 80, 'sesiones': [], 'estudiantes': [], 'totales': {'sesiones': 0}});
      return resp(200, {'umbralRiesgo': 80, 'sesiones': [
        for (var i = 0; i < 9; i++) {'sesionId': i, 'titulo': 'S$i', 'inicioRealUtc': '2026-11-${10 + i}T16:00:00Z', 'porcentajeAsistencia': 50.0 + i * 5}],
        'estudiantes': [{'estudianteId': 7, 'numeroCuenta': '20261001', 'nombreCompleto': 'Estudiante De Prueba Con Nombre Largo', 'porcentajeAsistencia': 40.0, 'enRiesgo': true}],
        'totales': {'sesiones': 9, 'registros': 20, 'presentes': 10, 'tardes': 3, 'ausentes': 5, 'justificados': 2, 'porcentajeAsistencia': 65.0, 'estudiantesEnRiesgo': 1}});
    }
    if (p == '/api/asignaturas/11/parametros-asistencia') {
      return resp(200, {'toleranciaMinutosPredeterminada': 10, 'porcentajeMinimoPredeterminado': 75.0});
    }
    return apiFeliz(rol)(o) as ResponseBody;
  }
}

Future<void> pequeno(WidgetTester t) async {
  t.view.physicalSize = const Size(960, 1920); // 320x640 dp
  await t.pumpAndSettle();
}

Future<void> escribir(WidgetTester t, Finder f, String texto) async {
  await t.ensureVisible(f);
  await t.pumpAndSettle();
  await t.enterText(f, texto);
  await t.pumpAndSettle();
}

/// Como `tocar`, pero antes deja vencer el SnackBar visible (4 s).
Future<void> toc(WidgetTester t, String key) async {
  if (find.byType(SnackBar).evaluate().isNotEmpty) {
    await t.pump(const Duration(seconds: 5));
    await t.pumpAndSettle();
  }
  await tocar(t, key);
}

/// Monta como [rol] y abre el detalle de la asignatura 11 (pestana Sesiones).
Future<void> abrirAsignatura(WidgetTester t, Backend b,
    {String rol = 'Docente', Manejador? manejador, double escala = 1,
    ThemeMode tema = ThemeMode.light}) async {
  await montar(t, manejador ?? (o) => b.manejar(o, rol),
      almacen: almacenConSesion(rol), escala: escala, tema: tema);
  if (escala > 1) await pequeno(t);
  if (rol == 'Administrador') {
    await toc(t, 'tarjeta_asignaturas');
  } else {
    await toc(t, 'nav_seccion');
  }
  await toc(t, 'asignatura_11');
}

Future<void> abrirSesion(WidgetTester t, Backend b,
    {String rol = 'Docente', double escala = 1, ThemeMode tema = ThemeMode.light}) async {
  await abrirAsignatura(t, b, rol: rol, escala: escala, tema: tema);
  await toc(t, 'sesion_5');
  expect(k('detalle_sesion'), findsOneWidget);
}

