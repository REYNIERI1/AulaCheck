import '../time/reloj.dart';

/// Códigos (`codigo`) de ProblemDetails que la app trata de forma especial.
abstract final class CodigosError {
  static const conflictoHorario = 'CONFLICTO_HORARIO';
  static const transicionNoPermitida = 'TRANSICION_NO_PERMITIDA';
  static const sesionNoEditable = 'SESION_NO_EDITABLE';
  static const operacionConcurrente = 'OPERACION_CONCURRENTE';
  static const margenEventosPendiente = 'MARGEN_EVENTOS_PENDIENTE';
  static const sesionCortaAdministrador = 'SESION_CORTA_REQUIERE_ADMINISTRADOR';
  static const sesionCortaConfirmacion = 'SESION_CORTA_REQUIERE_CONFIRMACION';
  static const estadoSinCambio = 'ESTADO_SIN_CAMBIO';
  static const participanteYaIdentificado = 'PARTICIPANTE_YA_IDENTIFICADO';
  static const estudianteNoMatriculado = 'ESTUDIANTE_NO_MATRICULADO';
}

const _mensajes = <String, String>{
  'INICIO_EN_PASADO':
      'El inicio de la sesión debe ser una fecha y hora futuras.',
  'ASIGNATURA_INACTIVA': 'La asignatura está inactiva.',
  'LIMITE_RECURRENCIA': 'La recurrencia generaría más de 100 sesiones. Acorte el rango o elija menos días.',
  'HORA_LOCAL_INVALIDA':
      'La hora indicada no es válida en la zona horaria académica.',
  'FUERA_DE_VENTANA': 'La sesión solo puede iniciarse dentro de su ventana: desde poco antes del inicio programado hasta el fin programado.',
  'DOCENTE_CON_SESION_EN_CURSO': 'El docente ya tiene otra sesión en curso. Finalícela antes de iniciar esta.',
  'OPERACION_CONCURRENTE':
      'Hay otra operación en curso sobre estos datos. Inténtelo de nuevo.',
  'REUNION_EXISTENTE': 'La sesión ya tiene una reunión simulada.',
  'SESION_NO_ACTIVA': 'La sesión no admite esta operación en su estado actual.',
  'PARTICIPANTE_YA_IDENTIFICADO': 'Ese participante ya está identificado.',
  'ESTUDIANTE_NO_MATRICULADO':
      'El estudiante no tiene matrícula activa en esta asignatura.',
  'LIMITE_EVENTOS': 'La reunión alcanzó el límite de eventos guardados.',
  'ESCENARIO_NO_ENCONTRADO': 'El escenario del simulador no existe.',
  'CONTEXTO_INVALIDO': 'El simulador no puede generar eventos para esta sesión en su estado actual.',
  'ERROR_SIMULADOR': 'El simulador de Zoom falló. Intente más tarde.',
  'SESION_CORTA_REQUIERE_ADMINISTRADOR': 'La sesión duró menos del mínimo permitido. Solo un Administrador puede procesarla.',
  'SESION_CORTA_REQUIERE_CONFIRMACION': 'La sesión duró menos del mínimo permitido. Se requiere confirmación para procesarla.',
  'ESTADO_SIN_CAMBIO': 'El estudiante ya tiene ese estado.',
  'SESION_NO_PROCESADA': 'La asistencia de esta sesión aún no se ha procesado.',
  'SESION_NO_FINALIZADA': 'La sesión aún no ha finalizado.',
  'LIMITE_EXPORTACION':
      'La exportación supera el límite de filas. Acote el rango de fechas.',
};

/// Mensaje en español para un `codigo`, o `null` si no hay mapeo (en ese caso
/// se muestra el `detail` del servidor).
String? mensajePorCodigo(
  String? codigo, {
  String? detail,
  String? estadoActual,
  DateTime? disponibleDesdeUtc,
}) {
  switch (codigo) {
    case null:
      return null;
    case CodigosError.conflictoHorario:
      // El detail enumera las sesiones en conflicto (sin datos personales).
      return detail ?? 'El horario choca con otra sesión del docente.';
    case CodigosError.transicionNoPermitida:
      return estadoActual == null
          ? 'La sesión ya no admite esta acción.'
          : 'La sesión ya no admite esta acción. Estado actual: $estadoActual.';
    case CodigosError.sesionNoEditable:
      return estadoActual == null
          ? 'La sesión ya no se puede editar.'
          : 'La sesión ya no se puede editar. Estado actual: $estadoActual.';
    case CodigosError.margenEventosPendiente:
      return disponibleDesdeUtc == null
          ? 'Aún no se puede procesar: falta el margen de espera de eventos tardíos.'
          : 'Aún no se puede procesar. Disponible desde: '
                '${formatearFechaHora(disponibleDesdeUtc)}.';
  }
  return _mensajes[codigo];
}
