import 'package:flutter/material.dart';

/// Material 3 con semilla índigo. Tarjetas de 16 dp y espaciado base de 8 dp.
abstract final class AppTheme {
  static const semilla = Color(0xFF3F51B5);
  static const espacio = 8.0;
  static const radioTarjeta = 16.0;
  static const anchoMaximo = 600.0;

  static ThemeData claro() => _tema(Brightness.light);
  static ThemeData oscuro() => _tema(Brightness.dark);

  static ThemeData _tema(Brightness brillo) {
    final esquema = ColorScheme.fromSeed(
      seedColor: semilla,
      brightness: brillo,
    );
    final forma = RoundedRectangleBorder(
      borderRadius: BorderRadius.circular(radioTarjeta),
    );
    return ThemeData(
      useMaterial3: true,
      colorScheme: esquema,
      materialTapTargetSize: MaterialTapTargetSize.padded,
      cardTheme: CardThemeData(
        shape: forma,
        margin: const EdgeInsets.symmetric(vertical: espacio / 2),
        clipBehavior: Clip.antiAlias,
      ),
      inputDecorationTheme: const InputDecorationTheme(
        border: OutlineInputBorder(),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(minimumSize: const Size(64, 48)),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(minimumSize: const Size(64, 48)),
      ),
      textButtonTheme: TextButtonThemeData(
        style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
      ),
    );
  }
}
