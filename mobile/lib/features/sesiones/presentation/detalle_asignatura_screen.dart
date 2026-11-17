import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../shared/widgets/acciones.dart';
import '../../dashboard/presentation/dashboard_tab.dart';
import '../../reportes/presentation/reportes_tab.dart';
import 'formulario_sesion.dart';
import 'parametros_tab.dart';
import 'providers_sesiones.dart';
import 'sesiones_tab.dart';

/// Detalle de una asignatura: Sesiones · Dashboard · Parámetros.
class DetalleAsignaturaScreen extends ConsumerStatefulWidget {
  const DetalleAsignaturaScreen({super.key, required this.asignaturaId});
  final int asignaturaId;

  @override
  ConsumerState<DetalleAsignaturaScreen> createState() =>
      _DetalleAsignaturaScreenState();
}

class _DetalleAsignaturaScreenState
    extends ConsumerState<DetalleAsignaturaScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabs = TabController(length: 4, vsync: this)
    ..addListener(() {
      if (mounted) setState(() {});
    });

  @override
  void dispose() {
    _tabs.dispose();
    super.dispose();
  }

  Future<void> _nuevaSesion() async {
    quitarAvisos(context);
    final creada = await Navigator.of(context).push<Object?>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => FormularioSesion(asignaturaId: widget.asignaturaId),
      ),
    );
    if (creada != null && mounted) avisar(context, TD.sesionCreada);
  }

  @override
  Widget build(BuildContext context) {
    final id = widget.asignaturaId;
    final asignatura = ref.watch(asignaturaProvider(id)).value;
    final prefijo = ref.watch(prefijoRolProvider);
    return Scaffold(
      key: const Key('detalle_asignatura'),
      appBar: AppBar(
        leading: BotonVolver(respaldo: '$prefijo/asignaturas'),
        title: Text(
          asignatura == null
              ? TD.asignaturas
              : '${asignatura.codigo} · ${asignatura.nombre}',
        ),
        bottom: TabBar(
          controller: _tabs,
          isScrollable: true,
          tabAlignment: TabAlignment.start,
          tabs: const [
            Tab(key: Key('tab_sesiones'), text: TD.tabSesiones),
            Tab(key: Key('tab_dashboard'), text: TD.tabDashboard),
            Tab(key: Key('tab_reportes'), text: TR.tabReportes),
            Tab(key: Key('tab_parametros'), text: TD.tabParametros),
          ],
        ),
      ),
      floatingActionButton: _tabs.index == 0
          ? FloatingActionButton(
              key: const Key('fab_nueva_sesion'),
              tooltip: TD.nuevaSesion,
              onPressed: _nuevaSesion,
              child: const Icon(Icons.add),
            )
          : null,
      body: TabBarView(
        controller: _tabs,
        children: [
          SesionesTab(asignaturaId: id),
          DashboardTab(
            asignaturaId: id,
            alVerSesiones: () => _tabs.animateTo(0),
          ),
          ReportesTab(
            asignaturaId: id,
            alVerSesiones: () => _tabs.animateTo(0),
          ),
          ParametrosTab(asignaturaId: id),
        ],
      ),
    );
  }
}
