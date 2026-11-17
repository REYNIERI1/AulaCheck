import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/config/textos_docente.dart';
import '../../../shared/widgets/acciones.dart';
import '../../../shared/widgets/contenido.dart';
import '../../../shared/widgets/estados.dart';
import '../domain/modelos_sesiones.dart';
import 'formulario_recurrentes.dart';
import 'formulario_sesion.dart';
import 'providers_sesiones.dart';
import 'widgets_sesion.dart';

/// Lista paginada de sesiones de una asignatura, con filtro por estado.
class SesionesTab extends ConsumerStatefulWidget {
  const SesionesTab({super.key, required this.asignaturaId});
  final int asignaturaId;

  @override
  ConsumerState<SesionesTab> createState() => _SesionesTabState();
}

class _SesionesTabState extends ConsumerState<SesionesTab> {
  int get _id => widget.asignaturaId;

  Future<void> _nuevaSesion() async {
    quitarAvisos(context);
    final creada = await Navigator.of(context).push<Object?>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => FormularioSesion(asignaturaId: _id),
      ),
    );
    if (creada != null && mounted) avisar(context, TD.sesionCreada);
  }

  Future<void> _recurrentes() async {
    quitarAvisos(context);
    final total = await Navigator.of(context).push<int>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => FormularioRecurrentes(asignaturaId: _id),
      ),
    );
    if (total != null && mounted) avisar(context, TD.sesionesCreadas(total));
  }

  Future<void> _cargarMas() async {
    try {
      await ref.read(listaSesionesProvider(_id).notifier).cargarMas();
    } catch (e) {
      if (mounted) avisarError(context, e);
    }
  }

  @override
  Widget build(BuildContext context) {
    final lista = ref.watch(listaSesionesProvider(_id));
    final filtro = ref.watch(filtroSesionesProvider(_id));
    void elegir(String? e) =>
        ref.read(filtroSesionesProvider(_id).notifier).elegir(e);

    return ListaAsync<ListaSesiones>(
      key: const Key('lista_sesiones'),
      centrarVacio: false,
      valor: lista,
      onRefrescar: () => ref.refresh(listaSesionesProvider(_id).future),
      onReintentar: () => ref.invalidate(listaSesionesProvider(_id)),
      esVacio: (l) => l.items.isEmpty,
      mensajeVacio: TD.sinSesiones,
      vacio: () => EstadoVacio(
        mensaje: filtro == null ? TE.sinSesionesTodas : TD.sinSesiones,
        titulo: filtro == null ? TE.sinSesionesTitulo : null,
        icono: Icons.event_note_rounded,
        etiquetaAccion: TE.crearSesion,
        claveAccion: const Key('vacio_crear_sesion'),
        onAccion: _nuevaSesion,
      ),
      encabezado: [
        Wrap(
          spacing: 8,
          runSpacing: 4,
          children: [
            ChoiceChip(
              key: const Key('filtro_todas'),
              label: const Text(TD.todas),
              selected: filtro == null,
              onSelected: (_) => elegir(null),
            ),
            for (final e in EstadoSesionClase.values)
              ChoiceChip(
                key: Key('filtro_${e.valorApi}'),
                avatar: Icon(e.icono, size: 18),
                label: Text(e.etiqueta),
                selected: filtro == e.valorApi,
                onSelected: (_) => elegir(e.valorApi),
              ),
          ],
        ),
        BotonAccion(
          key: const Key('boton_recurrentes'),
          texto: TD.sesionesRecurrentes,
          icono: Icons.event_repeat,
          onPressed: _recurrentes,
        ),
      ],
      construir: (l) => [
        for (final s in l.items) TarjetaSesion(s),
        Padding(
          padding: const EdgeInsets.symmetric(vertical: 8),
          child: Text(
            TD.mostrando(l.items.length, l.total),
            key: const Key('sesiones_conteo'),
            textAlign: TextAlign.center,
          ),
        ),
        if (l.hayMas)
          BotonAccion(
            key: const Key('cargar_mas'),
            texto: TD.cargarMas,
            icono: Icons.expand_more,
            onPressed: l.cargandoMas ? null : _cargarMas,
          ),
        // Espacio para que el FAB no tape el final de la lista.
        const SizedBox(height: 72),
      ],
    );
  }
}
