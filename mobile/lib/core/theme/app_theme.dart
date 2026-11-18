import 'package:flutter/material.dart';

/// Paleta del rediseño (boceto "Versión final").
abstract final class Paleta {
  /// Verde institucional UTH (primario).
  static const marca = Color(0xFF0B7A3B);

  /// Verde acento (secundario; "Presente", indicadores).
  static const verde = Color(0xFF1FA463);

  /// Fondo suave para chips y secciones.
  static const verdeSuave = Color(0xFFE8F6EE);
  static const fondo = Color(0xFFF3FAF5);
  static const borde = Color(0xFFD5E8DC);
  static const bordeTarjeta = Color(0xFFCFE6D8);
  static const sombra = Color(0x330B7A3B);
  static const ambar = Color(0xFFF5A524);
  static const rojo = Color(0xFFD64545);

  // Modo oscuro.
  static const fondoOscuro = Color(0xFF0C1712);
  static const tarjetaOscura = Color(0xFF15241C);
  static const bordeOscuro = Color(0xFF28402F);
  static const verdeClaro = Color(0xFF5FD08F);
  static const cabeceraOscura = Color(0xFF0E4D2B);
  static const verdeSuaveOscuro = Color(0xFF1B3A2B);
}

/// Material 3 con primario verde UTH `#0B7A3B`, fondo suave y tarjetas blancas con
/// sombra tenue. Radio de tarjeta 16 dp, espaciado base 8 dp.
abstract final class AppTheme {
  static const semilla = Paleta.marca;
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
            primary: Paleta.marca,
            onPrimary: Colors.white,
            tertiary: const Color(0xFFB9770E),
            tertiaryContainer: const Color(0xFFFDF0D8),
            onTertiaryContainer: const Color(0xFF45381C),
            secondary: Paleta.verde,
            onSecondary: Colors.white,
            secondaryContainer: Paleta.verdeSuave,
            onSecondaryContainer: const Color(0xFF0B3D20),
            primaryContainer: Paleta.verdeSuave,
            onPrimaryContainer: const Color(0xFF0B3D20),
            surface: Colors.white,
            surfaceContainerLowest: Colors.white,
            surfaceContainerLow: Paleta.fondo,
            outlineVariant: Paleta.borde,
            error: Paleta.rojo,
          )
        : esquema.copyWith(
            primary: Paleta.verdeClaro,
            onPrimary: const Color(0xFF06301A),
            tertiary: const Color(0xFFFFCA28),
            tertiaryContainer: const Color(0xFF45381C),
            onTertiaryContainer: const Color(0xFFFDF0D8),
            secondary: Paleta.verdeClaro,
            secondaryContainer: Paleta.verdeSuaveOscuro,
            onSecondaryContainer: const Color(0xFFD5F3E1),
            primaryContainer: Paleta.verdeSuaveOscuro,
            onPrimaryContainer: const Color(0xFFD5F3E1),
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
        backgroundColor: claro ? Paleta.marca : Paleta.cabeceraOscura,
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
            color: claro ? Paleta.bordeTarjeta : Paleta.bordeOscuro,
          ),
        ),
        color: claro ? Colors.white : Paleta.tarjetaOscura,
        elevation: claro ? 1.5 : 0,
        shadowColor: claro
            ? Paleta.sombra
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
      progressIndicatorTheme: ProgressIndicatorThemeData(
        color: esquema.primary,
        linearTrackColor: claro ? Paleta.verdeSuave : Paleta.verdeSuaveOscuro,
      ),
      chipTheme: ChipThemeData(
        selectedColor: claro ? Paleta.verdeSuave : Paleta.verdeSuaveOscuro,
        checkmarkColor: esquema.primary,
        shape: const StadiumBorder(),
        side: BorderSide(color: claro ? Paleta.borde : Paleta.bordeOscuro),
        backgroundColor: claro ? Colors.white : Paleta.tarjetaOscura,
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: claro ? Colors.white : Paleta.tarjetaOscura,
        surfaceTintColor: Colors.transparent,
        elevation: 6,
        shadowColor: Paleta.sombra,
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
