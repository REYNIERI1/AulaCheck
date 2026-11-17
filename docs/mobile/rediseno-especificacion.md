# Rediseño visual de AulaCheck (especificación)

Propiedad del arquitecto. Lo implementa `flutter-dev` en `mobile/`. **Referencia visual obligatoria:** el boceto "Boceto del Frontend – Versión final (Flutter)" que el usuario adjuntó (5 pantallas: login, Administrador, Docente, Sesión, Estudiante).

## Reglas
- **Solo apariencia.** No se tocan: backend, base de datos, contrato, permisos, repositorios, providers, rutas ni lógica de negocio. Las `Key`s existentes se conservan (las pruebas de QA dependen de ellas).
- **Sin dependencias nuevas.** Íconos de Material (variantes `_rounded`), ilustración dibujada con código.
- **Sin elementos ficticios:** nada que la API no soporte. "¿Olvidaste tu contraseña?" muestra un aviso informativo ("Comuníquese con el administrador"); no hay notificaciones (sin campana) ni "Pausar".
- **Métricas solo con datos reales** y cálculos correctos (ver "Datos" en cada pantalla).
- Se conservan el modo oscuro, la accesibilidad (`Semantics`, 48 dp, escala de texto hasta 2,0 en 320×640 sin desbordes) y el diseño adaptable (ancho máximo 600 dp).
- **Registro de avance:** al terminar cada etapa, agregar una línea a `docs/mobile/rediseno-avance.md` (etapa, archivos principales, estado de analyze/pruebas). Si el agente se corta, la sesión siguiente retoma desde ahí.
- **Pruebas durante el desarrollo:** solo `flutter analyze` y las pruebas específicas de lo que se toca. La suite completa y la QA se hacen al cierre.

## Etapa 1 – Tema y componentes reutilizables
- **Colores:** primario `#1E5BD8` (`ColorScheme.fromSeed` con ese color como semilla, `primary` forzado a `#1E5BD8` en claro), fondo `#F4F7FC`, superficies/tarjetas blancas, bordes muy suaves (`#E3E9F4`). Verde de éxito `#1F9D55`, ámbar `#F5A524`, rojo `#D64545`. Modo oscuro coherente (fondo `#0F1522`, tarjetas `#18202F`, primario más claro).
- **Tarjetas:** blancas, radio 16, sombra suave (elevación ~1 con color de sombra azulado de baja opacidad), sin borde pesado. `CardTheme` global.
- **Tipografía:** fuente del sistema con jerarquía clara: títulos semibold, cifras grandes bold. Opcional: Inter solo si ya está incluida como recurso; **no** agregar paquetes.
- **Componentes nuevos en `shared/widgets/`:**
  - `IconoAzulejo`: ícono sobre un cuadrado redondeado de fondo pastel del color del módulo.
  - `TarjetaIndicador`: azulejo + etiqueta + cifra grande (para rejillas 2×2); variante con fondo verde suave para el % de asistencia.
  - `TarjetaAcceso`: azulejo + etiqueta, centrado (accesos rápidos).
  - `FilaLista`: azulejo + título + subtítulo + chevron, dentro de una tarjeta blanca.
  - `CabeceraRol`: cabecera azul con esquinas inferiores redondeadas, avatar circular con iniciales, rol (grande) y saludo ("Hola, <nombre>"), sin campana.
  - `ChipPorcentaje`: pastilla verde/ámbar/roja según el %.
  - `BarraProgreso` y `DonaAsistencia` (CustomPainter o `fl_chart`, ya instalado) con el % al centro.
- Botones: relleno azul con radio 12, `OutlinedButton` con borde azul; campos con radio 12 y relleno blanco.

## Etapa 2 – Login, cabeceras y navegación
- **Login** (como el boceto): logo de birrete + "AulaCheck" + "Sistema de asistencia académica", campos de correo y contraseña con íconos, botón azul "Iniciar sesión", enlace "¿Olvidaste tu contraseña?" (aviso informativo), e **ilustración dibujada con código** al pie (edificio institucional con árboles y cielo, con `CustomPainter`; `ExcludeSemantics`). Conserva todas las `Key`s, validaciones y mensajes.
- **Cabecera** `CabeceraRol` en los inicios de los 3 roles.
- **Barra inferior** (Material 3, ícono + etiqueta, seleccionado en azul):
  - Administrador: Inicio · Canvas (hoy) · Perfil — se mantienen **los destinos actuales** (las rutas no cambian); solo cambian íconos y estilo.
  - Docente: Inicio · Asignaturas · Perfil.
  - Estudiante: Inicio · Asistencia · Asignaturas · Perfil.
  - (El boceto muestra Usuarios/Reportes/Ajustes y Sesiones/Asistencia, pero esas rutas no existen y no se crean en esta tarea.)

## Etapa 3 – Inicios por rol
- **Administrador:** rejilla 2×2 de `TarjetaIndicador` con datos reales: Asignaturas (total), Estudiantes (total), Usuarios (total) y "Sesiones hoy" (`GET /api/sesiones` con rango de hoy en hora local convertido a UTC, solo si el endpoint ya está en los repositorios; si requiere un repositorio nuevo, hacerlo en `features/inicio/data` sin cambiar el contrato). Tarjeta de Canvas con la última sincronización. "Accesos rápidos": `TarjetaAcceso` hacia lo que ya existe (Asignaturas, Canvas, Perfil/Parámetros por asignatura). No se muestra "Asistencia %" global (no hay endpoint).
- **Docente:** "Mis asignaturas" con `FilaLista` (nombre, "Sección X · N estudiantes", chevron), botón "+ Crear sesión" (borde azul; abre la asignatura elegida, o un selector si tiene varias), y "Sesiones recientes" con `FilaLista` + `ChipPorcentaje` (porcentaje real del reporte de esa sesión; si la sesión no está procesada, mostrar el estado en chip neutro, no un porcentaje).
- **Estudiante:** "Mis clases" con `FilaLista` (código y nombre, sección; **sin** nombre del profesor porque la API no lo devuelve), y "Mi asistencia" con una tarjeta por asignatura: % grande, `BarraProgreso`, "N de M sesiones" (presentes + tardes sobre sesiones; usar la fórmula del contrato) y los conteos por estado con ícono. Si no hay sesiones procesadas: "Aún no hay sesiones procesadas".

## Etapa 4 – Detalle de sesión
- Cabecera azul con flecha de regreso y "Sesión"; tarjeta con ícono de video, título de la asignatura y sección.
- Fila de estado: chip de estado (color según el estado) y **cronómetro**: en `EnCurso`, tiempo transcurrido desde `inicioRealUtc` (se actualiza cada segundo con un `Timer` cancelado en `dispose`, usando el reloj inyectable); en `Finalizada`/`Procesada`, la duración real (`finReal - inicioReal`); en `Programada`, "Inicia en HH:mm" o la fecha.
- **Botones de acción grandes** (según el estado, los mismos que hoy): Finalizar (rojo), Participantes (azul) y los demás acciones existentes; **sin "Pausar"**.
- **Pestañas** en lugar de secciones desplegables: Asistencia · Participantes · Línea de tiempo (y Auditoría como cuarta si cabe, con scroll). Cada pestaña reutiliza los widgets actuales; los datos se cargan al abrir la pestaña.
- **Asistencia:** `DonaAsistencia` con el % al centro y "N de M", leyenda con Presentes / Tardes / Ausentes (y Justificados) con cifras; botón primario ancho "Procesar asistencia" (cuando aplica); fila "Ajustes manuales" con chevron (abre la lista de ajustes existente).
- Conserva todas las acciones, diálogos, errores y `Key`s de la Fase 11.

## Etapa 5 – Consistencia
- Aplicar tema, componentes y cabecera donde aún no estén: listas de sesiones, formularios, reportes, historial, parámetros, perfil (con avatar de iniciales), Canvas, estados de carga/vacío/error.
- Revisar modo oscuro y escala de texto 2,0 en 320×640 en todas las pantallas tocadas.

## Pendientes no bloqueantes (registrar, no implementar)
- Pantallas "Usuarios" y "Ajustes" del Administrador y pestañas "Sesiones"/"Asistencia" globales del Docente del boceto (requieren rutas y endpoints que hoy no existen; P-17).
- Nombre del profesor en "Mis clases" (requiere cambio de API).
- Recuperación de contraseña real (requiere backend).
- Notificaciones.
