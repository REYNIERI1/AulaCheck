import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/date_symbol_data_local.dart';

import 'app.dart';
import 'core/config/entorno.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  Entorno.desdeDefines.validar();
  await initializeDateFormatting('es');
  runApp(const ProviderScope(child: AulaCheckApp()));
}
