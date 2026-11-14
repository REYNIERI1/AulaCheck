import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'core/config/textos.dart';
import 'core/router/app_router.dart';
import 'core/theme/app_theme.dart';
import 'features/auth/presentation/sesion_controller.dart';

class AulaCheckApp extends ConsumerStatefulWidget {
  const AulaCheckApp({super.key, this.themeMode = ThemeMode.system});

  /// Por defecto sigue al sistema; QA puede forzar claro u oscuro.
  final ThemeMode themeMode;

  @override
  ConsumerState<AulaCheckApp> createState() => _AulaCheckAppState();
}

class _AulaCheckAppState extends ConsumerState<AulaCheckApp>
    with WidgetsBindingObserver {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) {
      // Los timers pueden retrasarse con la app suspendida.
      ref.read(sesionControllerProvider.notifier).verificarExpiracion();
    }
  }

  @override
  Widget build(BuildContext context) {
    final router = ref.watch(routerProvider);
    return MaterialApp.router(
      title: Textos.appNombre,
      debugShowCheckedModeBanner: false,
      theme: AppTheme.claro(),
      darkTheme: AppTheme.oscuro(),
      themeMode: widget.themeMode,
      locale: const Locale('es'),
      supportedLocales: const [Locale('es')],
      localizationsDelegates: GlobalMaterialLocalizations.delegates,
      routerConfig: router,
    );
  }
}
