// QA Fase 13 - Parte 5 (Estudiante, P-22, UI real): login estudiante01; "Asistencia global"
// y tarjetas por asignatura; detalle con explicacion y marca de ajuste manual; pestana
// Asistencia con filtro; perfil con el % global; cerrar sesion y comprobar que el token
// anterior da 401 (el token nunca se imprime: solo el codigo HTTP).
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'ayudas_f13.dart';
import 'ayudas_guiada.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('f13-5: estudiante01 (P-22)', (t) async {
    await iniciarComo(t, 'estudiante01');
    await esperar(t, k('hero_estudiante'));
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    dato('estHero', textosDe(t, k('hero_estudiante')));
    final res = claves(t, 'resumen_');
    dato('estResumenes', res);
    for (final r in res) {
      await t.ensureVisible(k(r));
      await t.pumpAndSettle();
      dato('est_$r', textosDe(t, k(r)));
    }
    dato('estEnRiesgo', claves(t, 'en_riesgo_'));
    dato('estClases', claves(t, 'clase_'));

    // Detalle de DEMO-IS1 (2846).
    await toc(t, 'resumen_2846');
    await esperar(t, k('detalle_mi_asistencia'));
    await esperar(t, k('detalle_indicadores'));
    dato('estDetalleIndicadores', textosDe(t, k('detalle_indicadores')));
    final regs = claves(t, 'registro_estado_');
    dato('estRegistros', regs);
    for (final id in regs) {
      dato('est_$id', textosDe(t, k(id)));
      final s = id.substring('registro_estado_'.length);
      dato('est_registro_explicacion_$s', textosDe(t, k('registro_explicacion_$s')));
      dato('est_registro_ajuste_$s', k('registro_ajuste_$s').evaluate().isNotEmpty);
    }
    await toc(t, 'boton_volver');

    // Pestana Asistencia con filtro.
    await toc(t, 'nav_asistencia');
    await esperar(t, k('mi_asistencia'));
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    dato('estAsistenciaTodas', textosDe(t, k('registros_conteo')));
    await toc(t, 'filtro_asignatura_2846');
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    dato('estAsistenciaFiltrada', textosDe(t, k('registros_conteo')));
    dato('estAsistenciaFiltradaRegistros', claves(t, 'registro_estado_'));
    await toc(t, 'filtro_asignatura_todas');

    // Perfil con el % global.
    await toc(t, 'nav_perfil');
    await esperar(t, k('perfil_global'));
    dato('estPerfilGlobal',
        '${textosDe(t, k('perfil_global_sesiones'))} | ${textosDe(t, k('perfil_global_porcentaje'))}');
    dato('estPerfilMatriculas', claves(t, 'perfil_matricula_'));

    // Cerrar sesion: el token anterior debe dar 401.
    final token = tokenActual(t);
    dato('estadoAntesDeCerrar', await estadoConToken(token));
    await toc(t, 'perfil_cerrar_sesion');
    await esperar(t, k('login'));
    await t.pump(const Duration(seconds: 2));
    dato('estadoTrasCerrar', await estadoConToken(token));
    expect(await estadoConToken(token), 401);
  });
}
