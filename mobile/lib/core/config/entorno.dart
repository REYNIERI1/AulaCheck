import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// Configuración de entorno. La URL base se inyecta con
/// `--dart-define=API_BASE_URL=...`; nunca se escribe a mano en los servicios.
class Entorno {
  const Entorno({required this.apiBaseUrl});

  /// URL por defecto: alias del `localhost` de la PC dentro del emulador Android.
  static const urlPorDefecto = 'http://10.0.2.2:5250';

  static const _apiBaseUrl = String.fromEnvironment(
    'API_BASE_URL',
    defaultValue: urlPorDefecto,
  );

  /// Entorno construido a partir de `--dart-define`.
  static const desdeDefines = Entorno(apiBaseUrl: _apiBaseUrl);

  final String apiBaseUrl;

  /// En release la API debe servirse por HTTPS (el JWT viaja en una cabecera).
  void validar() {
    if (kReleaseMode && !apiBaseUrl.startsWith('https://')) {
      throw StateError('En release, API_BASE_URL debe usar https://.');
    }
  }
}

/// Entorno inyectable (QA puede sustituirlo).
final entornoProvider = Provider<Entorno>((ref) => Entorno.desdeDefines);
