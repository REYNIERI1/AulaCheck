import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../../core/config/textos.dart';

/// Secciones de la barra inferior: Inicio · (sección del rol) · Perfil.
enum SeccionesRol {
  administrador(Textos.navCanvas, Icons.sync_outlined, Icons.sync),
  docente(Textos.navAsignaturas, Icons.class_outlined, Icons.class_),
  estudiante(Textos.navAsignaturas, Icons.menu_book_outlined, Icons.menu_book);

  const SeccionesRol(this.seccion, this.icono, this.iconoActivo);
  final String seccion;
  final IconData icono;
  final IconData iconoActivo;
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
      body: navigationShell,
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
            icon: Icon(Icons.home_outlined),
            selectedIcon: Icon(Icons.home),
            label: Textos.navInicio,
          ),
          NavigationDestination(
            key: const Key('nav_seccion'),
            icon: Icon(secciones.icono),
            selectedIcon: Icon(secciones.iconoActivo),
            label: secciones.seccion,
          ),
          const NavigationDestination(
            key: Key('nav_perfil'),
            icon: Icon(Icons.person_outline),
            selectedIcon: Icon(Icons.person),
            label: Textos.navPerfil,
          ),
        ],
      ),
    );
  }
}
