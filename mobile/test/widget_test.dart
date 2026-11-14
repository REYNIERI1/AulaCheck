// Smoke test mínimo (flutter-dev). Las pruebas reales son de QA.
import 'package:aulacheck/app.dart';
import 'package:aulacheck/core/storage/almacen_seguro.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  testWidgets('sin sesión guardada, la app llega al login', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          almacenSeguroProvider.overrideWithValue(AlmacenEnMemoria()),
        ],
        child: const AulaCheckApp(),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('login_email')), findsOneWidget);
    expect(find.byKey(const Key('login_password')), findsOneWidget);
    expect(find.byKey(const Key('login_submit')), findsOneWidget);
  });
}
