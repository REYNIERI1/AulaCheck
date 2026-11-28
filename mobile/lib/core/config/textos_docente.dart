/// Textos de la Fase 11 (asignaturas, sesiones, simulador, asistencia y dashboard).
abstract final class TD {
  // Asignaturas
  static const asignaturas = 'Asignaturas';
  static const sinAsignaturas = 'No hay asignaturas registradas.';
  static const inactiva = 'Inactiva';
  static const tabSesiones = 'Sesiones';
  static const tabDashboard = 'Dashboard';
  static const tabParametros = 'Parámetros';
  static const volver = 'Volver';

  // Sesiones
  static const todas = 'Todas';
  static const sinSesiones = 'No hay sesiones con este filtro.';
  static const cargarMas = 'Cargar más';
  static String mostrando(int n, int total) => 'Mostrando $n de $total';
  static const nuevaSesion = 'Nueva sesión';
  static const sesionesRecurrentes = 'Sesiones recurrentes';
  static const crearSesiones = 'Crear sesiones';
  static const editarSesion = 'Editar sesión';
  static const titulo = 'Título';
  static const fecha = 'Fecha';
  static const fechaInicial = 'Fecha inicial';
  static const fechaFinal = 'Fecha final';
  static const horaInicio = 'Hora de inicio';
  static const duracion = 'Duración (minutos)';
  static const tolerancia = 'Tolerancia (minutos)';
  static const porcentajeMinimo = 'Porcentaje mínimo (%)';
  static const opcionalPredeterminado =
      'Opcional. Vacío = predeterminado de la asignatura.';
  static const diasSemana = 'Días de la semana';
  static const notaZona = 'La hora es la de Honduras (America/Tegucigalpa).';
  static const guardar = 'Guardar';
  static const crear = 'Crear';
  static const cancelar = 'Cancelar';
  static const cerrar = 'Cerrar';
  static const aceptar = 'Aceptar';
  static const sesionCreada = 'Sesión creada.';
  static const sesionActualizada = 'Sesión actualizada.';
  static String sesionesCreadas(int n) =>
      n == 1 ? 'Se creó 1 sesión.' : 'Se crearon $n sesiones.';
  static const vTituloObligatorio = 'Ingrese el título.';
  static const vTituloLargo = 'El título admite hasta 150 caracteres.';
  static const vFechaObligatoria = 'Seleccione la fecha.';
  static const vHoraObligatoria = 'Seleccione la hora.';
  static const vDuracion = 'La duración debe estar entre 15 y 480 minutos.';
  static const vTolerancia = 'La tolerancia debe estar entre 0 y 60 minutos.';
  static const vPorcentaje = 'El porcentaje debe estar entre 0 y 100.';
  static const vInicioFuturo = 'El inicio debe ser una fecha y hora futuras.';
  static const vDias = 'Seleccione al menos un día.';
  static const vRangoFechas =
      'La fecha final no puede ser anterior a la inicial.';
  static const vRangoMaximo = 'El rango admite hasta 183 días.';

  // Detalle de sesión
  static const sesion = 'Sesión';
  static const datos = 'Datos';
  static const estado = 'Estado';
  static const programado = 'Programado';
  static const real = 'Real';
  static const sinIniciar = 'Sin iniciar';
  static const parametrosPersonalizados = 'Parámetros personalizados';
  static const parametrosDeAsignatura = 'Parámetros de la asignatura';
  static const acciones = 'Acciones';
  static const editar = 'Editar';
  static const iniciar = 'Iniciar';
  static const cancelarSesion = 'Cancelar sesión';
  static const finalizar = 'Finalizar';
  static const vistaPrevia = 'Vista previa de asistencia';
  static const procesar = 'Procesar asistencia';
  static const verAsistencia = 'Ver asistencia';
  static const recalcular = 'Recalcular';
  static const sinAcciones = 'Esta sesión no admite más acciones.';
  static const confirmarIniciar = '¿Iniciar la sesión ahora?';
  static const confirmarFinalizar =
      '¿Finalizar la sesión ahora? Se cerrarán las conexiones abiertas.';
  static const confirmarCancelar = '¿Cancelar la sesión? No se puede deshacer.';
  static const motivoOpcional = 'Motivo (opcional)';
  static const vMotivoLargo = 'El motivo admite hasta 500 caracteres.';
  static const confirmarProcesar =
      '¿Procesar la asistencia? La sesión pasará a Procesada.';
  static const confirmarRecalcular =
      '¿Recalcular la asistencia con las participaciones vigentes? '
      'Los ajustes manuales se conservan.';
  static const sesionIniciada = 'Sesión iniciada.';
  static const sesionFinalizada = 'Sesión finalizada.';
  static const sesionCancelada = 'Sesión cancelada.';
  static const auditoria = 'Auditoría';
  static const sinAuditoria = 'Sin registros de auditoría.';

  // Reunión y simulador
  static const reunionSimulador = 'Reunión y simulador de Zoom';
  static const reunionJitsi = 'Reunión real (Jitsi)';
  static const reunionRealCreada = 'Reunión real creada.';
  static const datosRealesJitsi = 'Datos reales (Jitsi)';
  static const crearReunionJitsi = 'Crear reunión real (Jitsi)';
  static const unirmeModerador = 'Unirme como moderador';
  static const unirmeReunion = 'Unirme a la reunión';
  static const claseEnCurso = 'Clase en curso';
  static const jitsiAyudaDocente =
      'Los estudiantes entran desde su cuenta de AulaCheck. Las entradas y '
      'salidas llegan solas desde Jitsi; al finalizar la clase, procese la '
      'asistencia.';
  static const jitsiNoSeAbrio =
      'No se pudo abrir la reunión. Instale la app Jitsi Meet o use un '
      'navegador.';
  static const sinReunion = 'La sesión aún no tiene una reunión simulada.';
  static const crearReunion = 'Crear reunión simulada';
  static const reunionCreada = 'Reunión simulada creada.';
  static const reunionNoDisponible =
      'La reunión simulada solo se puede crear con la sesión Programada o En curso.';
  static const proveedor = 'Proveedor';
  static const idReunion = 'Id de la reunión';
  static const eventosGuardados = 'Eventos guardados';
  static const simuladorSoloActiva =
      'El simulador se habilita con la sesión En curso o Finalizada.';
  static const ejecutarEscenario = 'Ejecutar escenario';
  static const generarAleatorio = 'Generar aleatorio';
  static const escenarios = 'Escenarios del simulador';
  static const sinEscenarios = 'El simulador no tiene escenarios.';
  static const semilla = 'Semilla';
  static const participantes = 'Participantes (1–60)';
  static const noIdentificadosPct = '% no identificados (0–50)';
  static const reconexionesMax = 'Reconexiones máximas (0–5)';
  static const generar = 'Generar';
  static const vEntero = 'Ingrese un número entero.';
  static const vParticipantes = 'Debe estar entre 1 y 60.';
  static const vNoIdentificados = 'Debe estar entre 0 y 50.';
  static const vReconexiones = 'Debe estar entre 0 y 5.';
  static const resultadoIngesta = 'Resultado de la simulación';
  static const participaciones = 'Participaciones';
  static const sinParticipaciones = 'Aún no hay participaciones.';
  static const conectado = 'conectado';
  static const noIdentificados = 'No identificados';
  static const sinNoIdentificados = 'No hay participantes sin identificar.';
  static const vincular = 'Vincular';
  static const vincularCon = 'Vincular con un estudiante';
  static const sinMatriculados = 'No hay estudiantes con matrícula activa.';
  static const participanteVinculado = 'Participante vinculado.';
  static const lineaTiempo = 'Línea de tiempo';
  static const sinEventos = 'Aún no hay eventos.';

  // Asistencia
  static const asistencia = 'Asistencia';
  static const vistaPreviaTitulo = 'Vista previa (sin guardar)';
  static const advertenciaMargen =
      'Aún no pasó el margen de 15 minutos para eventos tardíos: '
      'el resultado puede cambiar y todavía no se puede procesar.';
  static const resumen = 'Resumen';
  static const total = 'Total';
  static const porcentajeAsistencia = 'Asistencia';
  static const conJustificados = 'Con justificados';
  static const sinFilas = 'No hay estudiantes en esta sesión.';
  static const ajusteManual = 'Ajuste manual';
  static const ajustar = 'Ajustar';
  static const historial = 'Historial';
  static const ajustarAsistencia = 'Ajustar asistencia';
  static const nuevoEstado = 'Nuevo estado';
  static const motivo = 'Motivo';
  static const vMotivoObligatorio = 'Ingrese el motivo (1 a 500 caracteres).';
  static const vEstadoObligatorio = 'Seleccione el nuevo estado.';
  static const asistenciaAjustada = 'Asistencia ajustada.';
  static const historialAjustes = 'Historial de ajustes';
  static const sinAjustes = 'Este estudiante no tiene ajustes manuales.';
  static const asistenciaProcesada = 'Asistencia procesada.';
  static const sesionCortaTitulo = 'Sesión corta';
  static const sesionCortaConfirmar =
      'La sesión duró menos del mínimo permitido. '
      '¿Confirma que desea procesarla de todos modos?';
  static const procesarIgual = 'Procesar de todos modos';
  static const resultadoRecalculo = 'Resultado del recálculo';
  static const sinCambiosEstado = 'Ningún estudiante cambió de estado.';
  static const noDisponibleAsistencia =
      'La asistencia está disponible cuando la sesión está Finalizada o Procesada.';

  // Dashboard
  static const sesionesProcesadas = 'Sesiones procesadas';
  static const asistenciaGeneral = 'Asistencia general';
  static const enRiesgo = 'Estudiantes en riesgo';
  static const asistenciaPorSesion = 'Asistencia por sesión (%)';
  static const distribucion = 'Distribución por estado';
  static const sinProcesadas =
      'El dashboard se llenará cuando procese la asistencia de una sesión.';
  static const sinRiesgo = 'Ningún estudiante está en riesgo.';

  // Parámetros
  static const parametrosTitulo = 'Parámetros predeterminados de asistencia';
  static const parametrosNota =
      'Se aplican a las sesiones nuevas. Cambiarlos no modifica las sesiones existentes.';
  static const soloLectura = 'Solo el Administrador puede editarlos.';
  static const parametrosGuardados = 'Parámetros guardados.';
}

/// Textos de la Fase 12 (reportes, historial, exportación y estudiante).
abstract final class TR {
  // Estudiante
  static const navAsistencia = 'Asistencia';
  static const miAsistencia = 'Mi asistencia';
  static const todas = 'Todas';
  static const sinRegistros = 'Aún no hay sesiones procesadas';
  static const cargarMas = 'Cargar más';
  static String mostrando(int n, int total) => 'Mostrando $n de $total';
  static const ajusteManual = 'Ajuste manual';
  static const resumenGlobal = 'Resumen global';
  static const totalSesiones = 'Sesiones procesadas';
  static const porcentajeGlobal = 'Asistencia global';
  static const sinDato = '—';
  static const misAsignaturas = 'Asignaturas matriculadas';
  static const sinMatriculas = 'No tiene matrículas registradas.';
  static const asignaturaNoEncontrada =
      'No se encontró esta asignatura entre sus matrículas.';

  // Reportes
  static const tabReportes = 'Reportes';
  static const rango = 'Rango de fechas (opcional)';
  static const desde = 'Desde';
  static const hasta = 'Hasta';
  static const aplicar = 'Aplicar';
  static const limpiar = 'Limpiar';
  static const vRango = 'La fecha "Hasta" no puede ser anterior a "Desde".';
  static const vRangoMaximo = 'El rango admite hasta 366 días.';
  static const soloEnRiesgo = 'Solo en riesgo';
  static const totales = 'Totales';
  static const estudiantes = 'Estudiantes';
  static const sinReporte =
      'Los reportes se llenarán cuando procese la asistencia de una sesión.';
  static const sinEnRiesgo = 'Ningún estudiante está en riesgo en este rango.';
  static const enRiesgo = 'En riesgo';
  static const matriculaRetirada = 'Matrícula retirada';
  static const cuenta = 'Cuenta';
  static const nombre = 'Nombre';
  static const sesiones = 'Sesiones';
  static const asistencia = 'Asistencia';
  static const conJustificados = 'Con justificados';
  static const promedioConexion = 'Promedio de conexión';
  static const registros = 'Registros';
  static const estudiantesEnRiesgo = 'Estudiantes en riesgo';

  // Historial
  static const historial = 'Historial del estudiante';
  static const historialSinRegistros = 'Sin registros en sus asignaturas';
  static const registrosTitulo = 'Registros';

  // Exportación
  static const exportarCsv = 'Exportar CSV';
  static const exportando = 'Exportando...';
  static String exportado(String nombre) => 'Archivo listo: $nombre';
  static String guardadoEnDescargas(String nombre) => 'Guardado en Descargas: $nombre';
}

/// Textos de los estados vacíos ilustrados.
abstract final class TE {
  static const sinSesionesTitulo = 'Aún no hay sesiones';
  static const sinProcesadasTitulo = 'Aún no hay sesiones procesadas';
  static const sinSesionesTodas = 'Cree la primera sesión de esta asignatura.';
  static const verSesiones = 'Ver sesiones';
  static const crearSesion = 'Crear sesión';
}
