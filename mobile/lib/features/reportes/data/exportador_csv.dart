import 'dart:convert';
import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:path_provider/path_provider.dart';
import 'package:share_plus/share_plus.dart';

import '../../../core/network/api_cliente.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';

/// Prefijo de la ruta que devuelve el guardado directo en la carpeta pública Descargas.
const rutaDescargas = 'Descargas/';

/// Resultado de una exportación. Nunca contiene el contenido del CSV.
class ArchivoExportado {
  const ArchivoExportado({required this.nombre, required this.ruta});
  final String nombre;

  /// Ruta del archivo guardado en el directorio temporal de la app.
  final String ruta;

  @override
  String toString() => 'ArchivoExportado($nombre)';
}

/// Descarga un CSV de la API, lo guarda y abre la hoja de compartir.
/// QA puede sustituirlo completo (`exportadorCsvProvider`).
abstract interface class ExportadorCsv {
  /// [path] es la ruta del contrato (p. ej. `/api/sesiones/5/asistencia.csv`).
  /// Lanza [ErrorApp] (`LIMITE_EXPORTACION`, `SESION_NO_PROCESADA`, red...).
  Future<ArchivoExportado> exportar(
    String path, {
    Map<String, dynamic>? query,
    required String nombrePorDefecto,
  });
}

/// Lado del dispositivo: guardar en el directorio temporal y compartir.
/// QA puede sustituir solo esta parte (`salidaArchivosProvider`) y conservar
/// la descarga real con el adaptador HTTP falso.
abstract interface class SalidaArchivos {
  /// Guarda los bytes y devuelve la ruta del archivo.
  Future<String> guardar(String nombre, Uint8List bytes);

  /// Abre la hoja de compartir del sistema.
  Future<void> compartir(String ruta, String nombre);
}

class SalidaArchivosDispositivo implements SalidaArchivos {
  const SalidaArchivosDispositivo();

  static const _canal = MethodChannel('aulacheck/descargas');

  @override
  Future<String> guardar(String nombre, Uint8List bytes) async {
    // Primero, directo a la carpeta pública Descargas (Android 10+). Si no se puede, queda en la carpeta
    // temporal de la app y el exportador abre la hoja de compartir como respaldo.
    try {
      final ruta = await _canal.invokeMethod<String>('guardar', {
        'nombre': nombre,
        'bytes': bytes,
        'tipo': 'text/csv',
      });
      if (ruta != null) return ruta;
    } on PlatformException {
      // respaldo abajo
    } on MissingPluginException {
      // respaldo abajo
    }
    final dir = await getTemporaryDirectory();
    final carpeta = Directory(
      '${dir.path}${Platform.pathSeparator}exportaciones',
    );
    await carpeta.create(recursive: true);
    final archivo = File('${carpeta.path}${Platform.pathSeparator}$nombre');
    await archivo.writeAsBytes(bytes, flush: true);
    return archivo.path;
  }

  @override
  Future<void> compartir(String ruta, String nombre) async {
    await SharePlus.instance.share(
      ShareParams(
        files: [XFile(ruta, mimeType: 'text/csv', name: nombre)],
        subject: nombre,
      ),
    );
  }
}

/// Nombre de archivo de `Content-Disposition` (o `null`). Se sanea: solo el
/// nombre base, caracteres seguros y extensión `.csv`.
String? nombreDeContentDisposition(String? cabecera) {
  if (cabecera == null) return null;
  final utf = RegExp(r"filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)")
      .firstMatch(cabecera);
  final simple = RegExp(r'filename\s*=\s*"?([^";]+)"?').firstMatch(cabecera);
  String? crudo;
  if (simple != null) crudo = simple.group(1);
  if (crudo == null && utf != null) {
    try {
      crudo = Uri.decodeComponent(utf.group(1)!);
    } catch (_) {
      crudo = null;
    }
  }
  return crudo == null ? null : sanearNombreArchivo(crudo);
}

String? sanearNombreArchivo(String nombre) {
  var n = nombre.trim().split(RegExp(r'[\\/]')).last;
  n = n.replaceAll(RegExp(r'[^A-Za-z0-9._-]'), '_');
  n = n.replaceAll(RegExp(r'^\.+'), '');
  if (n.isEmpty) return null;
  if (n.length > 100) n = n.substring(n.length - 100);
  return n.toLowerCase().endsWith('.csv') ? n : '$n.csv';
}

/// Implementación real: Dio (bytes) + [SalidaArchivos]. El contenido nunca se
/// registra en logs ni se muestra.
class ExportadorCsvApi implements ExportadorCsv {
  ExportadorCsvApi(this._dio, this._salida);
  final Dio _dio;
  final SalidaArchivos _salida;

  @override
  Future<ArchivoExportado> exportar(
    String path, {
    Map<String, dynamic>? query,
    required String nombrePorDefecto,
  }) async {
    final Response<List<int>> r;
    try {
      r = await _dio.get<List<int>>(
        path,
        queryParameters: query,
        options: Options(
          responseType: ResponseType.bytes,
          headers: {'Accept': 'text/csv, application/problem+json'},
        ),
      );
    } on DioException catch (e) {
      throw mapearDioError(_conCuerpoJson(e));
    }
    final datos = r.data;
    if (datos == null) throw const ErrorInesperado();
    final nombre =
        nombreDeContentDisposition(r.headers.value('content-disposition')) ??
        sanearNombreArchivo(nombrePorDefecto) ??
        'exportacion.csv';
    try {
      final ruta = await _salida.guardar(nombre, Uint8List.fromList(datos));
      // Guardado directo en Descargas: no se abre la hoja de compartir. Solo si no fue posible, se comparte.
      if (!ruta.startsWith(rutaDescargas)) await _salida.compartir(ruta, nombre);
      return ArchivoExportado(nombre: nombre, ruta: ruta);
    } on ErrorApp {
      rethrow;
    } catch (_) {
      throw const ErrorInesperado();
    }
  }

  /// Con `ResponseType.bytes`, el ProblemDetails de un error llega como bytes:
  /// se decodifica para poder leer `codigo` y `detail`.
  static DioException _conCuerpoJson(DioException e) {
    final r = e.response;
    final d = r?.data;
    if (r == null || d is! List<int>) return e;
    Object? cuerpo;
    try {
      cuerpo = jsonDecode(utf8.decode(d, allowMalformed: true));
    } catch (_) {
      cuerpo = null;
    }
    return e.copyWith(
      response: Response<Object?>(
        requestOptions: r.requestOptions,
        data: cuerpo,
        statusCode: r.statusCode,
        statusMessage: r.statusMessage,
        headers: r.headers,
      ),
    );
  }
}

final salidaArchivosProvider = Provider<SalidaArchivos>(
  (ref) => const SalidaArchivosDispositivo(),
);

final exportadorCsvProvider = Provider<ExportadorCsv>(
  (ref) => ExportadorCsvApi(
    ref.watch(dioProvider),
    ref.watch(salidaArchivosProvider),
  ),
);
