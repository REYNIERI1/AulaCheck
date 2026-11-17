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

## Ajuste de intensidad y estados vacíos (16-nov-2026)
A pedido del usuario ("demasiado gris, poco azul"), sin otro rediseño:
- **Más azul:** tarjetas con borde azul suave, azulejos e íconos azules, cifras de métricas en azul, títulos con barra azul, botones y chevrons azules; fondo claro y tarjetas blancas.
- **Tarjeta principal** (`TarjetaHero`, degradado azul) con datos reales en cada inicio:
  - Administrador: "Sesiones hoy", con tres métricas compactas debajo.
  - Docente: sus asignaturas y estudiantes, con "Crear sesión" integrado.
  - Estudiante: asistencia global real (presentes + tardes sobre sesiones procesadas); si no hay sesiones procesadas, un mensaje de estado vacío y no un 0 %.
- **Estados vacíos ilustrados** (`EstadoVacioIlustrado`): círculo azul con ícono, texto de ayuda y una acción útil ("Crear sesión", "Ver sesiones"), en sesiones, dashboard, reportes, "Sesiones recientes", pantallas del estudiante y listas del detalle de sesión. El dashboard vacío usa una ilustración decorativa sin cifras.
- **Distribución:** filtros fijos arriba en la lista de sesiones, texto de ayuda sin repetir, "Sesiones hoy" sin duplicar y espaciado entre el chip y la tarjeta principal.
- **Pruebas:** Flutter **323/323** y `flutter analyze` sin avisos (1 prueba ajustada y 1 archivo nuevo de estados vacíos). Capturas reales en el emulador exclusivo con y sin datos (la clase de demostración se creó por la API y se eliminó; huella de AulaCheckDB idéntica).
- **Pendiente menor (P-24):** las cifras de las tarjetas del dashboard de la asignatura siguen en color oscuro, no en azul como el resto de las métricas.

## No incluido a propósito (la API no lo soporta)
- Campana de notificaciones y "Pausar" sesión.
- Nombre del profesor en "Mis clases".
- Pantallas "Usuarios" y "Ajustes" del Administrador, y pestañas "Sesiones" y "Asistencia" globales del Docente.
- "% de asistencia" global del Administrador.
- Recuperación de contraseña real (solo aviso informativo).

## Incidente menor
En dos intentos de automatizar el login en el emulador, el texto cayó en el campo equivocado y la contraseña demo (documentada en el seed) apareció en capturas locales de `.tools`; se borraron y se repitió el flujo verificando la pantalla con `uiautomator`.
