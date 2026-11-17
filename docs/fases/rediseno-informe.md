# Rediseño visual de AulaCheck (informe)

**Fecha:** 16-nov-2026 · **Estado:** completado · **Especificación:** [rediseno-especificacion.md](../mobile/rediseno-especificacion.md) · **Avance:** [rediseno-avance.md](../mobile/rediseno-avance.md) · **Referencia:** boceto del frontend aportado por el usuario.

Solo apariencia: no cambiaron backend, base de datos, contrato, permisos, repositorios (salvo una consulta de solo lectura con filtros existentes), providers ni rutas. Sin dependencias nuevas.

## Qué se hizo
- **Tema:** azul `#1E5BD8`, fondo `#F4F7FC`, tarjetas blancas con sombra suave, campos y botones con radio 12, barra de aplicación azul con esquinas redondeadas y modo oscuro.
- **Componentes:** `IconoAzulejo`, `TarjetaIndicador`, `TarjetaAcceso`, `FilaLista`, `CabeceraRol`, `AvatarIniciales`, `ChipPorcentaje`, `BarraProgreso`, `DonaAsistencia` y otros, en `shared/widgets/componentes_ui.dart`.
- **Login:** logo de birrete, campos blancos, botón "Iniciar sesión", aviso informativo de recuperación de contraseña e ilustración del edificio dibujada con código.
- **Inicios por rol:**
  - Administrador: panel 2×2 (asignaturas, estudiantes, usuarios y sesiones de hoy, todos con datos reales), tarjeta de Canvas y accesos rápidos.
  - Docente: asignaturas con "Crear sesión" a todo el ancho y sesiones recientes con su estado o su % real.
  - Estudiante: "Mis clases" y "Mi asistencia" con % grande, barra de progreso y conteos.
- **Detalle de sesión:** cronómetro (en curso o duración real), acciones en una fila de azulejos, pestañas (Asistencia, Participantes, No identificados, Línea de tiempo y Auditoría) y dona con el % al centro; las acciones, errores y `Key`s de la Fase 11 se conservan.
- **Distintivo "Datos simulados":** en azul suave.
- **Accesibilidad:** escala de texto 2,0 en 320×640 sin desbordes y modo oscuro.

## Validación visual
Capturas reales en el emulador exclusivo (API real, Android 16) de login, Administrador, Docente, Sesión (en curso, finalizada y procesada) y Estudiante, comparadas con el boceto. Se corrigieron en dos tandas:
- chip rosa de "Datos simulados" (ahora azul);
- tarjeta resumen duplicada, doble "+" y botón "Crear sesión" angosto en el Docente;
- botones de acción apilados y bloque de Zoom que empujaba las pestañas;
- accesos rápidos incompletos del Administrador;
- títulos largos de "Mis clases", y % del estudiante sin el prefijo;
- colores apagados del anillo de la dona y su grosor.

## Pruebas
- Flutter **321/321** y `flutter analyze` sin avisos. Se ajustaron 3 pruebas de `inicios_test.dart` por cambios visuales legítimos.
- La clase de demostración de las capturas se creó por la API (sesión `[VERIF]` procesada) y se eliminó después; la huella de AulaCheckDB quedó idéntica.

## No incluido a propósito (la API no lo soporta)
- Campana de notificaciones y "Pausar" sesión.
- Nombre del profesor en "Mis clases".
- Pantallas "Usuarios" y "Ajustes" del Administrador, y pestañas "Sesiones" y "Asistencia" globales del Docente.
- "% de asistencia" global del Administrador.
- Recuperación de contraseña real (solo aviso informativo).

## Incidente menor
En dos intentos de automatizar el login en el emulador, el texto cayó en el campo equivocado y la contraseña demo (documentada en el seed) apareció en capturas locales de `.tools`; se borraron y se repitió el flujo verificando la pantalla con `uiautomator`.
