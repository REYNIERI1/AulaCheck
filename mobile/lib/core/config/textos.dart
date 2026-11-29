/// Textos de la interfaz, centralizados (todo en español).
abstract final class Textos {
  static const appNombre = 'AulaCheck';

  // Sesión
  static const sesionFinalizada =
      'Su sesión ha finalizado. Inicie sesión nuevamente.'; // 401 del servidor
  static const sesionExpirada =
      'Su sesión expiró. Inicie sesión nuevamente.'; // expiración local
  static const sesionCerradaTodas =
      'Se cerró la sesión en todos los dispositivos.';
  static const rolNoValido =
      'Su cuenta no tiene un rol válido para esta aplicación.';
  static const verificandoSesion = 'Verificando la sesión...';

  // Ingreso con huella o rostro
  static const biometriaEntrar = 'Entrar con huella o rostro';
  static const biometriaMotivoEntrar = 'Verifica tu identidad para entrar a AulaCheck';
  static const biometriaMotivoActivar =
      'Confirma con tu huella o rostro para activar el ingreso rápido';
  static const biometriaCredencialesInvalidas =
      'La contraseña guardada ya no es válida. Entra con tu contraseña y vuelve a activar la huella o el rostro.';
  static const biometriaOfertaTitulo = 'Ingreso con huella o rostro';
  static const biometriaOfertaTexto =
      'La próxima vez podrás entrar sin escribir tu contraseña. Se guardará cifrada solo en este teléfono.';
  static const biometriaAhoraNo = 'Ahora no';
  static const biometriaActivar = 'Activar';
  static const biometriaActivada = 'Ingreso con huella o rostro activado.';
  static const biometriaDesactivar = 'Desactivar ingreso con huella o rostro';
  static const biometriaDesactivada = 'Ingreso con huella o rostro desactivado.';

  // Login
  static const loginTitulo = 'Iniciar sesión';
  static const loginSubtitulo = 'Sistema de asistencia académica';
  static const olvidoContrasena = '¿Olvidaste tu contraseña?';
  static const olvidoContrasenaAviso =
      'Comuníquese con el administrador para restablecer su contraseña.';
  static const loginCorreo = 'Correo electrónico';
  static const loginContrasena = 'Contraseña';
  static const loginEntrar = 'Iniciar sesión';
  static const loginMostrarContrasena = 'Mostrar contraseña';
  static const loginOcultarContrasena = 'Ocultar contraseña';
  static const validacionCorreoObligatorio = 'Ingrese su correo.';
  static const validacionCorreoFormato =
      'Ingrese un correo con formato válido.';
  static const validacionCorreoLargo = 'El correo admite hasta 256 caracteres.';
  static const validacionContrasenaObligatoria = 'Ingrese su contraseña.';
  static const validacionContrasenaLarga =
      'La contraseña admite hasta 128 caracteres.';
  static const credencialesIncorrectas = 'Correo o contraseña incorrectos.';
  static const demasiadosIntentos = 'Demasiados intentos. Espere un momento.';
  static String podraIntentar(int s) => 'Podrá intentarlo de nuevo en $s s.';
  static const cuentaBloqueada =
      'La cuenta está bloqueada temporalmente. Intente más tarde.';

  // Errores generales
  static const revisarDatos = 'Revise los datos ingresados.';
  static const solicitudInvalida = 'La solicitud no es válida.';
  static const sinPermiso = 'No tiene permisos para realizar esta acción.';
  static const noEncontrado = 'No se encontró el recurso solicitado.';
  static const operacionNoCompletada = 'No se pudo completar la operación.';
  static String demasiadasSolicitudes(int? s) => s == null
      ? 'Demasiadas solicitudes. Espere e intente de nuevo.'
      : 'Demasiadas solicitudes. Espere $s s e intente de nuevo.';
  static const errorServidor =
      'Ocurrió un error en el servidor. Intente más tarde.';
  static const errorTiempo =
      'El servidor tardó demasiado en responder. Intente de nuevo.';
  static const errorRed = 'No se pudo conectar con el servidor.';
  static const errorInesperado = 'Ocurrió un error inesperado.';
  static const errorCerrarTodas =
      'No se pudo cerrar la sesión en todos los dispositivos. Intente de nuevo.';
  static const reintentar = 'Reintentar';
  static const cargando = 'Cargando...';

  // Distintivo
  static const datosSimulados = 'Datos simulados (Canvas y Zoom)';
  static const datosSimuladosDescripcion =
      'Los datos de Canvas y Zoom provienen de simuladores; '
      'no existe una integración real.';

  // Navegación
  static const navInicio = 'Inicio';
  static const navPerfil = 'Perfil';
  static const navAsignaturas = 'Asignaturas';
  static const navCanvas = 'Canvas';

  // Inicio
  static String bienvenida(String nombre) => 'Hola, $nombre';
  static const misAsignaturas = 'Mis asignaturas';
  static const miAsistencia = 'Mi asistencia';
  static const sesionesHoy = 'Sesiones hoy';
  static const accesosRapidos = 'Accesos rápidos';
  static const misClases = 'Mis clases';
  static const sesionesRecientes = 'Sesiones recientes';
  static const crearSesion = 'Crear sesión';
  static const elegirAsignatura = 'Elegir asignatura';
  static const sinSesionesRecientes = 'No hay sesiones recientes.';
  static const aunNoHaySesiones = 'Aún no hay sesiones';
  static String asistidasDe(int a, int m) => '$a de $m asistidas';
  static const sinAsignaturasDocente =
      'No tiene asignaturas asignadas por ahora.';
  static const sinMatriculas = 'No tiene matrículas registradas.';
  static const sinAsistencia =
      'Aún no hay asistencia registrada en sus asignaturas.';
  static const enRiesgo = 'En riesgo';
  static const matriculados = 'Matriculados';
  static const asignaturas = 'Asignaturas';
  static const estudiantes = 'Estudiantes';
  static const usuarios = 'Usuarios';
  static const sincronizacionCanvas = 'Sincronización Canvas';
  static const ultimaEjecucion = 'Última ejecución';
  static const sinSincronizaciones =
      'Aún no se ha ejecutado ninguna sincronización.';
  static const gestionPendiente =
      'Vista de solo lectura. La gestión completa se agregará más adelante.';
  static const verDetalle = 'Ver detalle';
  static const sesiones = 'Sesiones';
  static const sinSesionesProcesadas = 'Aún no hay sesiones procesadas';
  static const ayudaSinAsistencia =
      'Cuando su docente procese una clase verá aquí su asistencia.';
  static const asistencia = 'Asistencia';
  static const totalMatriculados = 'Estudiantes matriculados';

  // Perfil
  static const perfil = 'Perfil';
  static const nombre = 'Nombre';
  static const correo = 'Correo';
  static const rol = 'Rol';
  static const ultimoAcceso = 'Último acceso';
  static const codigoEmpleado = 'Código de empleado';
  static const departamento = 'Departamento';
  static const numeroCuenta = 'Número de cuenta';
  static const cerrarSesion = 'Cerrar sesión';
  static const cerrarTodas = 'Cerrar todas las sesiones';
  static const confirmarCerrarTodasTitulo = '¿Cerrar todas las sesiones?';
  static const confirmarCerrarTodas =
      'Se cerrará la sesión en todos sus dispositivos, incluido este.';
  static const cancelar = 'Cancelar';
  static const confirmar = 'Cerrar todas';
}
