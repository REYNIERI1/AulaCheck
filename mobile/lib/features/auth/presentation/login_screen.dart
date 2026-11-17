import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../core/network/error_app.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/contenido.dart';
import 'ilustracion_campus.dart';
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
    try {
      await ref
          .read(sesionControllerProvider.notifier)
          .iniciarSesion(_correo.text.trim(), _contrasena.text);
      // El router navega al inicio del rol.
    } catch (e) {
      if (!mounted) return;
      final err = mapearError(e, esLogin: true);
      setState(() {
        _error = err.mensaje;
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
      if (mounted) setState(() => _enviando = false);
    }
  }

  String? _errorServidor(String campo) {
    final l = _erroresCampo[campo];
    return (l == null || l.isEmpty) ? null : l.join('\n');
  }

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final bloqueado = _enviando || _segundosEspera > 0;
    return Scaffold(
      key: const Key('login'),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ContenidoCentrado(
              child: AutofillGroup(
                child: Form(
                  key: _form,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      const Center(
                        child: IconoAzulejo(
                          Icons.school_rounded,
                          tamano: 72,
                          key: Key('login_logo'),
                        ),
                      ),
                      const SizedBox(height: 12),
                      Text(
                        Textos.appNombre,
                        textAlign: TextAlign.center,
                        style: tema.textTheme.headlineMedium,
                      ),
                      Text(
                        Textos.loginSubtitulo,
                        textAlign: TextAlign.center,
                        style: tema.textTheme.bodyMedium,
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
                            validarContrasena(v) ?? _errorServidor('password'),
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
                      const SizedBox(height: 16),
                      const IlustracionCampus(),
                    ],
                  ),
                ),
              ),
            ),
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
