// Ingreso con huella o rostro (opcion B: contrasena guardada cifrada y desbloqueada con biometria).
import 'package:aulacheck/core/storage/almacen_seguro.dart';
import 'package:aulacheck/features/auth/data/biometria.dart';
import 'package:flutter_test/flutter_test.dart';

import 'helpers/app_de_prueba.dart';

class BiometriaFalsa implements Biometria {
  BiometriaFalsa({this.hay = true, this.acepta = true});
  bool hay;
  bool acepta;
  int pedidas = 0;
  @override
  Future<bool> disponible() async => hay;
  @override
  Future<bool> autenticar(String motivo) async {
    pedidas++;
    return acepta;
  }
}

void main() {
  testWidgets('Sin biometria activada el login no muestra el boton', (t) async {
    await montar(t, apiFeliz('Docente'), overrides: [biometriaProvider.overrideWithValue(BiometriaFalsa())]);
    expect(k('login'), findsOneWidget);
    expect(k('login_biometria'), findsNothing);
  });

  testWidgets('Tras entrar con contrasena se ofrece activar; al aceptar se guarda y luego se entra con huella', (t) async {
    final bio = BiometriaFalsa();
    final m = await montar(t, apiFeliz('Docente'), overrides: [biometriaProvider.overrideWithValue(bio)]);
    await enviarLogin(t);
    expect(k('dialogo_biometria'), findsOneWidget);
    await tocar(t, 'biometria_si');
    expect(m.almacen.datos[CredencialesBiometria.kCorreo], 'demo@uth.test');
    expect(m.almacen.datos[CredencialesBiometria.kClave], contrasenaSecreta);
    expect(find.text('Ingreso con huella o rostro activado.'), findsOneWidget);
    // Cerrar sesion conserva la biometria y el login muestra el boton.
    await tocar(t, 'nav_perfil');
    await tocar(t, 'perfil_cerrar_sesion');
    expect(k('login'), findsOneWidget);
    expect(m.almacen.datos[CredencialesBiometria.kClave], contrasenaSecreta);
    expect(k('login_biometria'), findsOneWidget);
    expect(k('login_submit'), findsOneWidget, reason: 'la contrasena sigue disponible');
    await tocar(t, 'login_biometria');
    expect(k('inicio_docente'), findsOneWidget);
    expect(k('dialogo_biometria'), findsNothing, reason: 'no se vuelve a ofrecer');
    sinErrores(t);
  });

  testWidgets('Si se rechaza la oferta no se guarda nada', (t) async {
    final m = await montar(t, apiFeliz('Docente'), overrides: [biometriaProvider.overrideWithValue(BiometriaFalsa())]);
    await enviarLogin(t);
    await tocar(t, 'biometria_no');
    expect(m.almacen.datos.containsKey(CredencialesBiometria.kClave), isFalse);
  });

  testWidgets('Huella fallida no entra; contrasena guardada invalida se borra', (t) async {
    final bio = BiometriaFalsa(acepta: false);
    final m = await montar(
      t,
      apiFeliz('Docente', {'/api/auth/login': (o) => resp(401, {'detail': 'x'})}),
      almacen: AlmacenEnMemoria({CredencialesBiometria.kCorreo: 'demo@uth.test', CredencialesBiometria.kClave: 'vieja'}),
      overrides: [biometriaProvider.overrideWithValue(bio)],
    );
    await tocar(t, 'login_biometria');
    expect(k('login'), findsOneWidget);
    expect(m.api.a('/api/auth/login'), isEmpty, reason: 'sin huella no se intenta');
    bio.acepta = true;
    await tocar(t, 'login_biometria');
    expect(find.textContaining('La contraseña guardada ya no es válida'), findsOneWidget);
    expect(m.almacen.datos.containsKey(CredencialesBiometria.kClave), isFalse);
    expect(k('login_biometria'), findsNothing);
  });
}
