import 'package:flutter/material.dart';

/// Paleta del rediseño (boceto "Versión final").
abstract final class Paleta {
  static const azul = Color(0xFF1E5BD8);
  static const fondo = Color(0xFFF4F7FC);
  static const borde = Color(0xFFE3E9F4);
  static const verde = Color(0xFF1F9D55);
  static const ambar = Color(0xFFF5A524);
  static const rojo = Color(0xFFD64545);

  // Modo oscuro.
  static const fondoOscuro = Color(0xFF0F1522);
  static const tarjetaOscura = Color(0xFF18202F);
  static const bordeOscuro = Color(0xFF2A3447);
  static const azulClaro = Color(0xFF8DB1FF);
}

/// Material 3 con primario `#1E5BD8`, fondo suave y tarjetas blancas con
/// sombra tenue. Radio de tarjeta 16 dp, espaciado base 8 dp.
abstract final class AppTheme {
  static const semilla = Paleta.azul;
  static const espacio = 8.0;
  static const radioTarjeta = 16.0;
  static const radioControl = 12.0;
  static const anchoMaximo = 600.0;

  static ThemeData claro() => _tema(Brightness.light);
  static ThemeData oscuro() => _tema(Brightness.dark);

  static ThemeData _tema(Brightness brillo) {
    final claro = brillo == Brightness.light;
    var esquema = ColorScheme.fromSeed(seedColor: semilla, brightness: brillo);
    esquema = claro
        ? esquema.copyWith(
            primary: Paleta.azul,
            onPrimary: Colors.white,
            surface: Colors.white,
            surfaceContainerLowest: Colors.white,
            surfaceContainerLow: Paleta.fondo,
            outlineVariant: Paleta.borde,
            error: Paleta.rojo,
          )
        : esquema.copyWith(
            primary: Paleta.azulClaro,
            onPrimary: const Color(0xFF0B1B3F),
            surface: Paleta.tarjetaOscura,
            surfaceContainerLowest: Paleta.fondoOscuro,
            surfaceContainerLow: Paleta.tarjetaOscura,
            outlineVariant: Paleta.bordeOscuro,
          );
    final fondo = claro ? Paleta.fondo : Paleta.fondoOscuro;
    final forma = RoundedRectangleBorder(
      borderRadius: BorderRadius.circular(radioTarjeta),
    );
    final formaControl = RoundedRectangleBorder(
      borderRadius: BorderRadius.circular(radioControl),
    );
    final base = ThemeData(brightness: brillo).textTheme;
    final textos = base.copyWith(
      headlineSmall: base.headlineSmall?.copyWith(fontWeight: FontWeight.w700),
      headlineMedium: base.headlineMedium?.copyWith(
        fontWeight: FontWeight.w700,
      ),
      titleLarge: base.titleLarge?.copyWith(fontWeight: FontWeight.w600),
      titleMedium: base.titleMedium?.copyWith(fontWeight: FontWeight.w600),
      titleSmall: base.titleSmall?.copyWith(fontWeight: FontWeight.w600),
    );
    OutlineInputBorder borde(Color c, [double w = 1]) => OutlineInputBorder(
      borderRadius: BorderRadius.circular(radioControl),
      borderSide: BorderSide(color: c, width: w),
    );
    return ThemeData(
      useMaterial3: true,
      colorScheme: esquema,
      scaffoldBackgroundColor: fondo,
      textTheme: textos.apply(
        bodyColor: esquema.onSurface,
        displayColor: esquema.onSurface,
      ),
      materialTapTargetSize: MaterialTapTargetSize.padded,
      appBarTheme: AppBarTheme(
        backgroundColor: claro ? Paleta.azul : Paleta.tarjetaOscura,
        foregroundColor: Colors.white,
        elevation: 0,
        scrolledUnderElevation: 0,
        centerTitle: false,
        iconTheme: const IconThemeData(color: Colors.white),
        titleTextStyle: textos.titleLarge?.copyWith(color: Colors.white),
        shape: const RoundedRectangleBorder(
          borderRadius: BorderRadius.vertical(bottom: Radius.circular(20)),
        ),
      ),
      tabBarTheme: TabBarThemeData(
        labelColor: Colors.white,
        unselectedLabelColor: Colors.white70,
        indicatorColor: Colors.white,
        dividerColor: Colors.transparent,
      ),
      cardTheme: CardThemeData(
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(radioTarjeta),
          side: BorderSide(
            color: claro ? const Color(0xFFD6E3FA) : const Color(0xFF2A3A5C),
          ),
        ),
        color: claro ? Colors.white : Paleta.tarjetaOscura,
        elevation: claro ? 1.5 : 0,
        shadowColor: claro
            ? const Color(0x331E5BD8)
            : Colors.black.withValues(alpha: 0.4),
        surfaceTintColor: Colors.transparent,
        margin: const EdgeInsets.symmetric(vertical: espacio / 2),
        clipBehavior: Clip.antiAlias,
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: claro ? Colors.white : Paleta.tarjetaOscura,
        surfaceTintColor: Colors.transparent,
        shape: forma,
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: claro ? Colors.white : Paleta.tarjetaOscura,
        border: borde(claro ? Paleta.borde : Paleta.bordeOscuro),
        enabledBorder: borde(claro ? Paleta.borde : Paleta.bordeOscuro),
        focusedBorder: borde(esquema.primary, 2),
        errorBorder: borde(esquema.error),
        focusedErrorBorder: borde(esquema.error, 2),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          minimumSize: const Size(64, 48),
          shape: formaControl,
          textStyle: const TextStyle(fontWeight: FontWeight.w600),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          minimumSize: const Size(64, 48),
          shape: formaControl,
          foregroundColor: esquema.primary,
          side: BorderSide(color: esquema.primary),
          textStyle: const TextStyle(fontWeight: FontWeight.w600),
        ),
      ),
      textButtonTheme: TextButtonThemeData(
        style: TextButton.styleFrom(
          minimumSize: const Size(48, 48),
          foregroundColor: esquema.primary,
        ),
      ),
      chipTheme: ChipThemeData(
        shape: const StadiumBorder(),
        side: BorderSide(color: claro ? Paleta.borde : Paleta.bordeOscuro),
        backgroundColor: claro ? Colors.white : Paleta.tarjetaOscura,
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: claro ? Colors.white : Paleta.tarjetaOscura,
        surfaceTintColor: Colors.transparent,
        elevation: 6,
        shadowColor: const Color(0x331E5BD8),
        indicatorColor: esquema.primary.withValues(alpha: 0.14),
        iconTheme: WidgetStateProperty.resolveWith(
          (s) => IconThemeData(
            color: s.contains(WidgetState.selected)
                ? esquema.primary
                : esquema.onSurfaceVariant,
          ),
        ),
        labelTextStyle: WidgetStateProperty.resolveWith(
          (s) => TextStyle(
            fontSize: 12,
            fontWeight: s.contains(WidgetState.selected)
                ? FontWeight.w700
                : FontWeight.w500,
            color: s.contains(WidgetState.selected)
                ? esquema.primary
                : esquema.onSurfaceVariant,
          ),
        ),
      ),
      floatingActionButtonTheme: FloatingActionButtonThemeData(
        backgroundColor: esquema.primary,
        foregroundColor: esquema.onPrimary,
        shape: formaControl,
      ),
      dividerTheme: DividerThemeData(
        color: claro ? Paleta.borde : Paleta.bordeOscuro,
      ),
    );
  }
}
