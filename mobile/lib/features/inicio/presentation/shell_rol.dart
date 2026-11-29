import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../auth/presentation/bienvenida.dart';
import '../../auth/presentation/oferta_biometria.dart';

import '../../../core/config/textos.dart';
import '../../../core/config/textos_docente.dart';

/// Destino intermedio de la barra inferior (entre Inicio y Perfil).
class SeccionNav {
  const SeccionNav(this.clave, this.etiqueta, this.icono, this.iconoActivo);
  final String clave;
  final String etiqueta;
  final IconData icono;
  final IconData iconoActivo;
}

const _asignaturasDocente = SeccionNav(
  'nav_seccion',
  Textos.navAsignaturas,
  Icons.class_rounded,
  Icons.class_rounded,
);

/// Barra inferior por rol: Inicio · (secciones del rol) · Perfil.
/// El Estudiante tiene dos secciones desde la Fase 12 (Asistencia y Asignaturas).
enum SeccionesRol {
  administrador([
    SeccionNav(
      'nav_seccion',
      Textos.navCanvas,
      Icons.sync_alt_rounded,
      Icons.sync_alt_rounded,
    ),
  ]),
  docente([_asignaturasDocente]),
  estudiante([
    SeccionNav(
      'nav_asistencia',
      TR.navAsistencia,
      Icons.fact_check_outlined,
      Icons.fact_check_rounded,
    ),
    SeccionNav(
      'nav_seccion',
      Textos.navAsignaturas,
      Icons.menu_book_rounded,
      Icons.menu_book_rounded,
    ),
  ]);

  const SeccionesRol(this.secciones);
  final List<SeccionNav> secciones;
}

class ShellRol extends StatelessWidget {
  const ShellRol({
    super.key,
    required this.secciones,
    required this.navigationShell,
  });

  final SeccionesRol secciones;
  final StatefulNavigationShell navigationShell;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: Stack(
        fit: StackFit.expand,
        children: [
          navigationShell,
          const BienvenidaSesion(),
          const OfertaBiometriaDialogo(),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        key: const Key('barra_navegacion'),
        selectedIndex: navigationShell.currentIndex,
        onDestinationSelected: (i) => navigationShell.goBranch(
          i,
          initialLocation: i == navigationShell.currentIndex,
        ),
        destinations: [
          const NavigationDestination(
            key: Key('nav_inicio'),
            icon: Icon(Icons.home_rounded),
            selectedIcon: Icon(Icons.home_rounded),
            label: Textos.navInicio,
          ),
          for (final s in secciones.secciones)
            NavigationDestination(
              key: Key(s.clave),
              icon: Icon(s.icono),
              selectedIcon: Icon(s.iconoActivo),
              label: s.etiqueta,
            ),
          const NavigationDestination(
            key: Key('nav_perfil'),
            icon: Icon(Icons.person_rounded),
            selectedIcon: Icon(Icons.person_rounded),
            label: Textos.navPerfil,
          ),
        ],
      ),
    );
  }
}
