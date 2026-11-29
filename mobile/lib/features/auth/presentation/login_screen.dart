import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../shared/widgets/contenido.dart';
import '../data/biometria.dart';
import 'ilustracion_campus.dart';
import 'marca_login.dart';
import 'sesion_controller.dart';

final _formatoCorreo = RegExp(r'^[^\s@]+@[^\s@]+\.[^\s@]+$');

/// Validación del correo (refleja la del servidor; el servidor es la autoridad).
String? validarCorreo(String? v) {
  final t = (v ?? '').trim();
  if (t.isEmpty) return Textos.validacionCorreoObligatorio;
  if (t.length > 256) return Textos.validacionCorreoLargo;
  if (!_formatoCorreo.hasMatch(t)) return Textos.validacionCorreoFormato;
  return null;
}

/// Validación de la contraseña: no se recorta ni se transforma.
String? validarContrasena(String? v) {
  if (v == null || v.isEmpty) return Textos.validacionContrasenaObligatoria;
  if (v.length > 128) return Textos.validacionContrasenaLarga;
  return null;
}

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _form = GlobalKey<FormState>();
  final _correo = TextEditingController();
  final _contrasena = TextEditingController();

  bool _enviando = false;
  bool _ocultar = true;
  String? _error;
  String? _avisoSesion;
  Map<String, List<String>> _erroresCampo = const {};
  int _segundosEspera = 0;
  Timer? _cuenta;
  bool _usandoBiometria = false;

  @override
  void initState() {
    super.initState();
    final estado = ref.read(sesionControllerProvider);
    if (estado is SesionNoAutenticada) _avisoSesion = estado.motivo;
  }

  @override
  void dispose() {
    _cuenta?.cancel();
    _correo.dispose();
    _contrasena.dispose();
    super.dispose();
  }

  void _iniciarCuenta(Duration d) {
    _cuenta?.cancel();
    _segundosEspera = d.inSeconds;
    if (_segundosEspera <= 0) return;
    _cuenta = Timer.periodic(const Duration(seconds: 1), (t) {
      if (!mounted) return t.cancel();
      setState(() {
        _segundosEspera--;
        if (_segundosEspera <= 0) t.cancel();
      });
    });
  }

  Future<void> _enviar() async {
    if (_enviando || _segundosEspera > 0) return;
    setState(() {
      _erroresCampo = const {};
      _error = null;
    });
    if (!(_form.currentState?.validate() ?? false)) return;

    setState(() {
      _enviando = true;
      _avisoSesion = null;
    });
    // Se leen antes del await: al iniciar sesión el router desmonta esta pantalla.
    final bio = ref.read(biometriaProvider);
    final cred = ref.read(credencialesBiometriaProvider);
    final oferta = ref.read(ofertaBiometriaProvider.notifier);
    final correo = _correo.text.trim();
    final clave = _contrasena.text;
    final porBiometria = _usandoBiometria;
    try {
      await ref
          .read(sesionControllerProvider.notifier)
          .iniciarSesion(correo, clave);
      // El router navega al inicio del rol. Si el teléfono admite huella o rostro y aún no se
      // activó, se ofrece activarla (una vez, después de la bienvenida).
      if (!porBiometria && await bio.disponible() && !await cred.activadas()) {
        oferta.ofrecer(correo, clave);
      }
    } catch (e) {
      if (!mounted) return;
      final err = mapearError(e, esLogin: true);
      if (porBiometria && err is ErrorCredenciales) {
        // La contraseña guardada ya no sirve (se cambió): se borra y se vuelve a la contraseña.
        await cred.borrar();
        ref.invalidate(ingresoBiometricoProvider);
      }
      setState(() {
        _error = porBiometria && err is ErrorCredenciales
            ? Textos.biometriaCredencialesInvalidas
            : err.mensaje;
        switch (err) {
          case ErrorCredenciales():
            _contrasena.clear();
          case ErrorValidacion(:final campos):
            _erroresCampo = campos;
          case ErrorDemasiadasSolicitudes(:final reintentarEn):
            if (reintentarEn != null) _iniciarCuenta(reintentarEn);
          default:
            break;
        }
      });
      if (err is ErrorValidacion) _form.currentState?.validate();
    } finally {
      _usandoBiometria = false;
      if (mounted) setState(() => _enviando = false);
    }
  }

  /// Entrar con huella o rostro: verifica la biometría y usa el correo y la contraseña guardados.
  Future<void> _entrarConBiometria() async {
    if (_enviando || _segundosEspera > 0) return;
    final bio = ref.read(biometriaProvider);
    final cred = ref.read(credencialesBiometriaProvider);
    if (!await bio.autenticar(Textos.biometriaMotivoEntrar)) return;
    final datos = await cred.leer();
    if (datos == null || !mounted) return;
    _correo.text = datos.$1;
    _contrasena.text = datos.$2;
    _usandoBiometria = true;
    await _enviar();
  }

  String? _errorServidor(String campo) {
    final l = _erroresCampo[campo];
    return (l == null || l.isEmpty) ? null : l.join('\n');
  }

  @override
  Widget build(BuildContext context) {
    final base = Theme.of(context);
    final borde = OutlineInputBorder(
      borderRadius: BorderRadius.circular(16),
      borderSide: const BorderSide(color: Color(0xFFD5E3DB)),
    );
    // Tema verde UTH solo para esta pantalla.
    final oscuro = base.brightness == Brightness.dark;
    final tema = oscuro
        ? base
        : base.copyWith(
            brightness: Brightness.light,
            colorScheme: ColorScheme.fromSeed(
              seedColor: PaletaLogin.verde,
              primary: PaletaLogin.verde,
              brightness: Brightness.light,
            ),
            inputDecorationTheme: InputDecorationTheme(
              filled: true,
              fillColor: Colors.white,
              border: borde,
              enabledBorder: borde,
              disabledBorder: borde,
              focusedBorder: borde.copyWith(
                borderSide: const BorderSide(
                  color: PaletaLogin.verde,
                  width: 1.6,
                ),
              ),
              contentPadding: const EdgeInsets.symmetric(
                horizontal: 16,
                vertical: 16,
              ),
              prefixIconColor: PaletaLogin.tinta,
              suffixIconColor: PaletaLogin.tinta,
            ),
            filledButtonTheme: FilledButtonThemeData(
              style: FilledButton.styleFrom(
                backgroundColor: PaletaLogin.verde,
                foregroundColor: Colors.white,
                minimumSize: const Size.fromHeight(54),
                shape: RoundedRectangleBorder(
                  borderRadius: BorderRadius.circular(16),
                ),
                textStyle: const TextStyle(
                  fontSize: 18,
                  fontWeight: FontWeight.w700,
                ),
              ),
            ),
            textButtonTheme: TextButtonThemeData(
              style: TextButton.styleFrom(
                foregroundColor: PaletaLogin.verde,
                textStyle: const TextStyle(
                  fontSize: 16,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
          );
    final bloqueado = _enviando || _segundosEspera > 0;
    return Theme(
      data: tema,
      child: Scaffold(
        key: const Key('login'),
        backgroundColor: oscuro ? null : Colors.white,
        body: Stack(
          children: [
            if (!oscuro) const Positioned.fill(child: FondoOndasLogin()),
            SafeArea(child: _contenido(tema, bloqueado)),
          ],
        ),
      ),
    );
  }

  Widget _contenido(ThemeData tema, bool bloqueado) {
    return LayoutBuilder(
      builder: (context, c) => SingleChildScrollView(
        keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
        child: ConstrainedBox(
          constraints: BoxConstraints(minHeight: c.maxHeight),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.spaceBetween,
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(24, 16, 24, 0),
                child: ContenidoCentrado(
                  child: AutofillGroup(
                    child: Form(
                      key: _form,
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          const CabeceraMarcas(),
                          const SizedBox(height: 20),
                          const Center(
                            child: LogoBirrete(key: Key('login_logo')),
                          ),
                          const SizedBox(height: 12),
                          Text.rich(
                            TextSpan(
                              children: [
                                TextSpan(
                                  text: '${Textos.appNombre} – ',
                                  style: TextStyle(
                                    color: tema.colorScheme.onSurface,
                                  ),
                                ),
                                TextSpan(
                                  text: 'UTH',
                                  style: TextStyle(
                                    color: tema.colorScheme.primary,
                                  ),
                                ),
                              ],
                            ),
                            textAlign: TextAlign.center,
                            style: tema.textTheme.headlineMedium?.copyWith(
                              fontWeight: FontWeight.w900,
                              fontSize: 30,
                            ),
                          ),
                          const SizedBox(height: 2),
                          Text(
                            Textos.loginSubtitulo,
                            textAlign: TextAlign.center,
                            style: tema.textTheme.bodyLarge?.copyWith(
                              color: tema.colorScheme.onSurface,
                            ),
                          ),
                          const SizedBox(height: 24),
                          if (_avisoSesion != null) ...[
                            _Aviso(
                              key: const Key('login_aviso_sesion'),
                              texto: _avisoSesion!,
                              icono: Icons.info_outline,
                              fondo: tema.colorScheme.secondaryContainer,
                              texto2: tema.colorScheme.onSecondaryContainer,
                            ),
                            const SizedBox(height: 16),
                          ],
                          TextFormField(
                            key: const Key('login_email'),
                            controller: _correo,
                            enabled: !_enviando,
                            keyboardType: TextInputType.emailAddress,
                            textInputAction: TextInputAction.next,
                            autofillHints: const [AutofillHints.email],
                            autocorrect: false,
                            decoration: const InputDecoration(
                              labelText: Textos.loginCorreo,
                              prefixIcon: Icon(Icons.email_outlined),
                            ),
                            validator: (v) =>
                                validarCorreo(v) ?? _errorServidor('email'),
                          ),
                          const SizedBox(height: 16),
                          TextFormField(
                            key: const Key('login_password'),
                            controller: _contrasena,
                            enabled: !_enviando,
                            obscureText: _ocultar,
                            enableSuggestions: false,
                            autocorrect: false,
                            textInputAction: TextInputAction.done,
                            autofillHints: const [AutofillHints.password],
                            onFieldSubmitted: (_) => _enviar(),
                            decoration: InputDecoration(
                              labelText: Textos.loginContrasena,
                              prefixIcon: const Icon(Icons.lock_outline),
                              suffixIcon: IconButton(
                                key: const Key('login_toggle_password'),
                                tooltip: _ocultar
                                    ? Textos.loginMostrarContrasena
                                    : Textos.loginOcultarContrasena,
                                icon: Icon(
                                  _ocultar
                                      ? Icons.visibility_outlined
                                      : Icons.visibility_off_outlined,
                                ),
                                onPressed: () =>
                                    setState(() => _ocultar = !_ocultar),
                              ),
                            ),
                            validator: (v) =>
                                validarContrasena(v) ??
                                _errorServidor('password'),
                          ),
                          const SizedBox(height: 16),
                          if (_error != null) ...[
                            _Aviso(
                              key: const Key('login_error'),
                              texto: _segundosEspera > 0
                                  ? '$_error ${Textos.podraIntentar(_segundosEspera)}'
                                  : _error!,
                              icono: Icons.error_outline,
                              fondo: tema.colorScheme.errorContainer,
                              texto2: tema.colorScheme.onErrorContainer,
                            ),
                            const SizedBox(height: 16),
                          ],
                          FilledButton(
                            key: const Key('login_submit'),
                            onPressed: bloqueado ? null : _enviar,
                            child: _enviando
                                ? Semantics(
                                    label: Textos.cargando,
                                    child: const SizedBox(
                                      key: Key('login_progreso'),
                                      width: 24,
                                      height: 24,
                                      child: CircularProgressIndicator(
                                        strokeWidth: 3,
                                      ),
                                    ),
                                  )
                                : const Text(Textos.loginEntrar),
                          ),
                          // Solo aparece si se activó el ingreso con huella o rostro en este teléfono.
                          if (ref.watch(ingresoBiometricoProvider).value ??
                              false) ...[
                            const SizedBox(height: 12),
                            OutlinedButton.icon(
                              key: const Key('login_biometria'),
                              onPressed: bloqueado ? null : _entrarConBiometria,
                              icon: const Icon(Icons.fingerprint_rounded),
                              label: const Text(Textos.biometriaEntrar),
                            ),
                          ],
                          TextButton(
                            key: const Key('login_olvido'),
                            onPressed: () => ScaffoldMessenger.of(context)
                              ..hideCurrentSnackBar()
                              ..showSnackBar(
                                const SnackBar(
                                  content: Text(Textos.olvidoContrasenaAviso),
                                ),
                              ),
                            child: const Text(Textos.olvidoContrasena),
                          ),
                        ],
                      ),
                    ),
                  ),
                ),
              ),
              const Padding(
                padding: EdgeInsets.only(top: 16),
                child: IlustracionCampus(),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _Aviso extends StatelessWidget {
  const _Aviso({
    super.key,
    required this.texto,
    required this.icono,
    required this.fondo,
    required this.texto2,
  });

  final String texto;
  final IconData icono;
  final Color fondo;
  final Color texto2;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      liveRegion: true,
      child: Container(
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: fondo,
          borderRadius: BorderRadius.circular(12),
        ),
        child: Row(
          children: [
            ExcludeSemantics(child: Icon(icono, color: texto2)),
            const SizedBox(width: 8),
            Expanded(
              child: Text(texto, style: TextStyle(color: texto2)),
            ),
          ],
        ),
      ),
    );
  }
}
