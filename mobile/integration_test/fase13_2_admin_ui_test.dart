// QA Fase 13 - Parte 2 (Administrador, UI real, antes del margen): inicio con cifras,
// lista de asignaturas, parametros (editar y restaurar 10/75), Canvas (solo lectura),
// perfil y cierre de sesion. Canvas es SIMULADO.
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'ayudas_guiada.dart';

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('f13-2: admin recorre su UI', (t) async {
    await iniciarComo(t, 'admin');
    await esperar(t, k('tarjeta_sesiones_hoy'));
    await t.pump(const Duration(seconds: 3));
    await t.pumpAndSettle();
    dato('adminSesionesHoy', textosDe(t, k('tarjeta_sesiones_hoy')));
    dato('adminAsignaturas', textosDe(t, k('tarjeta_asignaturas')));
    dato('adminEstudiantes', textosDe(t, k('tarjeta_estudiantes')));
    dato('adminUsuarios', textosDe(t, k('tarjeta_usuarios')));
    dato('adminCanvasTarjeta', textosDe(t, k('tarjeta_canvas')));

    await toc(t, 'tarjeta_asignaturas');
    await esperar(t, k('asignaturas_admin'));
    dato('adminListaAsignaturas', claves(t, 'asignatura_'));
    await abrirAsignatura(t);
    await toc(t, 'tab_parametros');
    await esperar(t, k('parametros_tolerancia'));
    String valores() =>
        '${(t.widget(k('parametros_tolerancia')) as dynamic).controller.text}/'
        '${(t.widget(k('parametros_porcentaje')) as dynamic).controller.text}';
    dato('parametrosIniciales', valores());
    await escribir(t, 'parametros_tolerancia', '15');
    await escribir(t, 'parametros_porcentaje', '80');
    await toc(t, 'parametros_guardar');
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    dato('parametrosEditados', valores());
    await escribir(t, 'parametros_tolerancia', '10');
    await escribir(t, 'parametros_porcentaje', '75');
    await toc(t, 'parametros_guardar');
    await t.pump(const Duration(seconds: 2));
    await t.pumpAndSettle();
    dato('parametrosRestaurados', valores());

    await toc(t, 'boton_volver');
    await toc(t, 'nav_seccion');
    await esperar(t, k('canvas_admin'));
    dato('canvasDetalle', textosDe(t, k('sincronizacion_detalle')));
    await toc(t, 'nav_perfil');
    await esperar(t, k('perfil_nombre'));
    dato('adminPerfil',
        '${textosDe(t, k('perfil_nombre'))} | ${textosDe(t, k('perfil_correo'))} | ${textosDe(t, k('perfil_rol'))}');
    await toc(t, 'perfil_cerrar_sesion');
    await esperar(t, k('login'));
  });
}
