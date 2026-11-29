import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos.dart';
import '../../../core/network/mapeo_errores.dart';
import '../../../core/time/reloj.dart';
import '../../../shared/widgets/componentes_ui.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/distintivo_simulado.dart';
import '../../auth/data/biometria.dart';
import '../../auth/domain/modelos_auth.dart';
import '../../auth/presentation/sesion_controller.dart';
import 'perfil_estudiante.dart';
import 'providers_inicio.dart';

/// Perfil (de `GET /api/auth/me`), cerrar sesión y cerrar todas las sesiones.
class PerfilScreen extends ConsumerStatefulWidget {
  const PerfilScreen({super.key});

  @override
  ConsumerState<PerfilScreen> createState() => _PerfilScreenState();
}

class _PerfilScreenState extends ConsumerState<PerfilScreen> {
  bool _cerrandoTodas = false;

  Future<void> _cerrarTodas() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        key: const Key('dialogo_cerrar_todas'),
        title: const Text(Textos.confirmarCerrarTodasTitulo),
        content: const Text(Textos.confirmarCerrarTodas),
        actions: [
          TextButton(
            key: const Key('dialogo_cancelar'),
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text(Textos.cancelar),
          ),
          FilledButton(
            key: const Key('dialogo_confirmar'),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text(Textos.confirmar),
          ),
        ],
      ),
    );
    if (ok != true || !mounted) return;
    setState(() => _cerrandoTodas = true);
    final messenger = ScaffoldMessenger.of(context);
    try {
      await ref
          .read(sesionControllerProvider.notifier)
          .cerrarTodasLasSesiones();
    } catch (e) {
      messenger.showSnackBar(SnackBar(content: Text(mapearError(e).mensaje)));
    } finally {
      if (mounted) setState(() => _cerrandoTodas = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final perfil = ref.watch(perfilProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(Textos.perfil)),
      body: ListaAsync<PerfilResponse>(
        key: const Key('perfil'),
        valor: perfil,
        onRefrescar: () {
          ref.invalidate(resumenAsistenciaProvider);
          ref.invalidate(matriculasEstudianteProvider);
          return ref.refresh(perfilProvider.future);
        },
        onReintentar: () => ref.invalidate(perfilProvider),
        esVacio: (_) => false,
        mensajeVacio: '',
        encabezado: const [
          Align(alignment: Alignment.centerLeft, child: DistintivoSimulado()),
        ],
        construir: (p) => [
          _CabeceraPerfil(p),
          _DatosPerfil(p),
          // Fase 12: perfil ampliado del Estudiante.
          if (p.rol == Rol.estudiante) const PerfilEstudianteExtra(),
          const SizedBox(height: 16),
          OutlinedButton.icon(
            key: const Key('perfil_cerrar_sesion'),
            onPressed: _cerrandoTodas
                ? null
                : () => ref
                      .read(sesionControllerProvider.notifier)
                      .cerrarSesion(),
            icon: const Icon(Icons.logout),
            label: const Text(Textos.cerrarSesion),
          ),
          const SizedBox(height: 8),
          FilledButton.tonalIcon(
            key: const Key('perfil_cerrar_todas'),
            onPressed: _cerrandoTodas ? null : _cerrarTodas,
            icon: _cerrandoTodas
                ? const SizedBox(
                    width: 18,
                    height: 18,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : const Icon(Icons.devices_other),
            label: const Text(Textos.cerrarTodas),
          ),
          if (ref.watch(ingresoBiometricoProvider).value ?? false) ...[
            const SizedBox(height: 8),
            TextButton.icon(
              key: const Key('perfil_biometria_desactivar'),
              onPressed: () async {
                await ref.read(credencialesBiometriaProvider).borrar();
                ref.invalidate(ingresoBiometricoProvider);
                if (context.mounted) {
                  ScaffoldMessenger.of(context)
                    ..hideCurrentSnackBar()
                    ..showSnackBar(
                      const SnackBar(content: Text(Textos.biometriaDesactivada)),
                    );
                }
              },
              icon: const Icon(Icons.fingerprint_rounded),
              label: const Text(Textos.biometriaDesactivar),
            ),
          ],
        ],
      ),
    );
  }
}

class _DatosPerfil extends StatelessWidget {
  const _DatosPerfil(this.p);
  final PerfilResponse p;

  @override
  Widget build(BuildContext context) {
    Widget fila(String k, String v, IconData i, String key) => ListTile(
      key: Key(key),
      leading: Icon(i),
      title: Text(k),
      subtitle: Text(v),
    );
    return Card(
      child: Column(
        children: [
          fila(
            Textos.nombre,
            p.nombreCompleto,
            Icons.person_outline,
            'perfil_nombre',
          ),
          fila(Textos.correo, p.email, Icons.email_outlined, 'perfil_correo'),
          fila(
            Textos.rol,
            p.rol?.valorApi ?? '-',
            Icons.badge_outlined,
            'perfil_rol',
          ),
          if (p.docente != null) ...[
            fila(
              Textos.codigoEmpleado,
              p.docente!.codigoEmpleado,
              Icons.work_outline,
              'perfil_codigo_empleado',
            ),
            if (p.docente!.departamento != null)
              fila(
                Textos.departamento,
                p.docente!.departamento!,
                Icons.apartment_outlined,
                'perfil_departamento',
              ),
          ],
          if (p.estudiante != null)
            fila(
              Textos.numeroCuenta,
              p.estudiante!.numeroCuenta,
              Icons.numbers,
              'perfil_numero_cuenta',
            ),
          if (p.ultimoAccesoUtc != null)
            fila(
              Textos.ultimoAcceso,
              formatearFechaHora(p.ultimoAccesoUtc!),
              Icons.access_time,
              'perfil_ultimo_acceso',
            ),
        ],
      ),
    );
  }
}

/// Avatar con iniciales, nombre y rol en la parte superior del perfil.
class _CabeceraPerfil extends StatelessWidget {
  const _CabeceraPerfil(this.p);
  final PerfilResponse p;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Padding(
      key: const Key('perfil_avatar'),
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: Column(
        children: [
          ExcludeSemantics(
            child: CircleAvatar(
              radius: 36,
              backgroundColor: tema.colorScheme.primary,
              child: Text(
                iniciales(p.nombreCompleto),
                style: tema.textTheme.headlineSmall?.copyWith(
                  color: tema.colorScheme.onPrimary,
                  fontWeight: FontWeight.w800,
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
