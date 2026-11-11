# Guía de autenticación para el cliente Flutter

Destinatarios: agente `flutter-dev` (implementación, Fase 10) y `qa-tester` (pruebas).
Fuente de verdad: [`docs/contrato-api.md`](../contrato-api.md), sección "Fase 3". Esta guía **no** cambia el contrato. Si encuentra una diferencia, prevalece el contrato. Repórtela al coordinador.

Stack previsto (ver `docs/plan-desarrollo.md`): Riverpod, Dio, go_router, flutter_secure_storage.

> La app consume **solo la API de AulaCheck**. Canvas y Zoom son **simuladores** del backend. No existe una integración real, y la app nunca se conecta a ellos.

Los bloques de Dart de este documento son **bocetos**. Sirven de orientación y no se copiaron de código compilado. Ajuste las versiones de los paquetes y las APIs exactas al implementarlos.

---

## 1. URL base por entorno

| Entorno | URL base | Estado |
|---|---|---|
| Emulador Android (AVD exclusivo de AulaCheck) | `http://10.0.2.2:5250` | Previsto. Requiere que el usuario autorice el AVD |
| Pruebas de widgets o unitarias | Sin red: se usa un `HttpClientAdapter` o un repositorio falso | Permitido |
| Dispositivo físico | `http://<IP-de-la-PC>:5250` | **NO autorizado por ahora**: exige abrir el firewall de Windows y que la API escuche en otra interfaz además de `localhost` |
| Producción | `https://…` | Fuera del alcance del proyecto. **Debe ser HTTPS** |

`10.0.2.2` es el alias que usa el emulador para referirse al `localhost` de la PC anfitriona. Solo funciona dentro del emulador.

La URL **no** se escribe a mano en el código: se inyecta con `--dart-define`.

```dart
// lib/core/config/app_config.dart (boceto)
class AppConfig {
  static const apiBaseUrl = String.fromEnvironment(
    'API_BASE_URL',
    defaultValue: 'http://10.0.2.2:5250',
  );
}
```

```text
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5250
```

> No ejecute `flutter run`, `flutter install` ni `adb install` hasta que el usuario autorice el AVD exclusivo de AulaCheck (`CLAUDE.md`, regla 12). Nunca use el emulador que el usuario tiene abierto.

## 2. HTTP sin cifrar en desarrollo (Android)

Desde Android 9 (API 28), **el tráfico HTTP sin cifrar está bloqueado por defecto**. La API de desarrollo usa solo `http://` (en este proyecto HTTPS no está habilitado, ver `CLAUDE.md` §3), así que sin un ajuste Dio fallará con un error de conexión del tipo *"Cleartext HTTP traffic to 10.0.2.2 not permitted"*.

Solución: permita el tráfico sin cifrar **solo para `10.0.2.2` y `localhost`** y **solo en el build de debug**. **No** use `android:usesCleartextTraffic="true"` global ni lo agregue al manifiesto `main`.

`mobile/android/app/src/debug/res/xml/network_security_config.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<network-security-config>
    <!-- SOLO DEBUG: la API de desarrollo de AulaCheck usa HTTP en el puerto 5250 -->
    <domain-config cleartextTrafficPermitted="true">
        <domain includeSubdomains="false">10.0.2.2</domain>
        <domain includeSubdomains="false">localhost</domain>
    </domain-config>
</network-security-config>
```

`mobile/android/app/src/debug/AndroidManifest.xml` (Gradle lo fusiona con el manifiesto principal solo en debug):

```xml
<manifest xmlns:android="http://schemas.android.com/apk/res/android"
          xmlns:tools="http://schemas.android.com/tools">
    <uses-permission android:name="android.permission.INTERNET"/>
    <application
        android:networkSecurityConfig="@xml/network_security_config"
        tools:replace="android:networkSecurityConfig"/>
</manifest>
```

- El manifiesto `main` debe declarar `android.permission.INTERNET`, porque en release también se necesita red.
- En release **no** hay excepción de texto plano. **En producción la API debe servirse por HTTPS**: el JWT viaja en una cabecera y por HTTP podría interceptarse. El contrato lo exige ("En producción, JWT exige HTTPS").
- Si se agrega una URL de release, valide al arrancar que empiece por `https://`. Por ejemplo, con un `assert` o fallando de forma explícita cuando `kReleaseMode` esté activo.

## 3. Flujo de login

### Petición

`POST {API_BASE_URL}/api/auth/login` · `Content-Type: application/json` · sin `Authorization`.

```json
{ "email": "docente1@demo.aulacheck.test", "password": "••••••••" }
```

Validación en el cliente antes de enviar (refleja la del servidor, pero el servidor sigue siendo la autoridad):
- email obligatorio, con formato de correo y como máximo 256 caracteres. Recórtele los espacios (`trim`).
- contraseña obligatoria y como máximo 128 caracteres. **No** la recorte ni la transforme.
- Deshabilite el botón mientras haya una petición en curso, para evitar envíos dobles que consuman intentos del límite.

### Respuestas

| Código | Significado (contrato) | Qué hace la app | Mensaje al usuario |
|---|---|---|---|
| **200** | Credenciales válidas | Guarda la sesión (§4), programa el cierre por expiración (§6) y navega según el rol (§7) | — |
| **400** | Falta un campo, el formato es inválido o se supera una longitud | Muestra los errores de cada campo a partir de `errors` cuando sea posible (§8) | "Revise los datos ingresados." y el detalle de cada campo |
| **401** | Correo inexistente, contraseña incorrecta o usuario inactivo | **No** borra ninguna sesión (no la hay) ni redirige. Limpia solo el campo de contraseña | **"Credenciales inválidas."** |
| **429** | Límite por IP superado o cuenta bloqueada temporalmente. Trae la cabecera `Retry-After` (segundos) | Deshabilita el botón durante `Retry-After` segundos y muestra la cuenta regresiva. **No** reintenta automáticamente | "Demasiados intentos. Intente más tarde." y, si hay `Retry-After`, "Podrá intentarlo de nuevo en N s." |
| Red / timeout | Sin respuesta | Mantiene los datos del formulario | "No se pudo conectar con el servidor. Verifique su conexión e intente de nuevo." |
| 5xx | Error del servidor | — | "Ocurrió un error en el servidor. Intente más tarde." |

Reglas de privacidad en la UI:
- **Nunca** indique si el correo existe, si la cuenta está inactiva o si está bloqueada. El 401 es siempre "Credenciales inválidas.", y el 429 no distingue entre el límite por IP y el bloqueo de la cuenta.
- No muestre el `detail` del servidor de forma literal si no está en la tabla del §8. Use el mensaje mapeado.
- No precargue la contraseña ni la guarde nunca.

### Ejemplo de 200 (contrato)

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs...",
  "tokenType": "Bearer",
  "expiresAtUtc": "2026-11-11T19:00:00Z",
  "expiresInSeconds": 3600,
  "user": { "id": 1, "email": "docente1@demo.aulacheck.test", "nombreCompleto": "[DEMO] ...", "rol": "Docente" }
}
```

### Ejemplos de error (forma ProblemDetails, RFC 9457)

El contrato fija el tipo de contenido (`application/problem+json`) y los mensajes. Los campos exactos (`type`, `title`, `detail`, `traceId`) son ilustrativos. El cliente debe tolerar que alguno falte.

```json
// 401
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2", "title": "Credenciales inválidas.", "status": 401 }
```

```json
// 429 (cabecera: Retry-After: 60)
{ "title": "Demasiados intentos. Intente más tarde.", "status": 429 }
```

```json
// 400 de validación
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "email": ["El correo no tiene un formato válido."] }
}
```

> Las claves de `errors` podrían llegar como `email`/`Email` según la configuración del backend. Compárelas sin distinguir mayúsculas (ver observaciones en el informe de integración).

## 4. Almacenamiento del token

- Use **`flutter_secure_storage`**, que en Android guarda los datos cifrados con claves del Keystore.
- **Nunca** guarde el token en `SharedPreferences`, en archivos, en la base de datos local ni en el estado persistido de Riverpod.
- **Nunca** escriba en logs, `print`, `debugPrint`, Crashlytics ni mensajes de error el token, la contraseña, la cabecera `Authorization` ni el cuerpo del login.
- Guarde solo lo necesario: `accessToken`, `expiresAtUtc` (ISO-8601) y, opcionalmente, el `user` serializado para pintar la UI sin red. El rol guardado es **solo de presentación**.
- Al **cerrar sesión** (manualmente, por un 401 o por expiración) se borran **todas** las claves de la sesión (`deleteAll` del espacio de nombres de AulaCheck, o cada clave una por una) y se invalida el estado en memoria.
- Al arrancar la app: lea el almacenamiento. Si no hay token o ya expiró (aplicando el margen del §6), bórrelo y vaya al login. Si es válido, puede llamar a `GET /api/auth/me` para confirmar la sesión (un 401 la cierra).

```dart
// Boceto
const _kToken = 'aulacheck.accessToken';
const _kExpiresAt = 'aulacheck.expiresAtUtc';
const _kUser = 'aulacheck.user';

class SecureSessionStorage {
  SecureSessionStorage(this._storage);
  final FlutterSecureStorage _storage;

  Future<void> save(LoginResponse r) async {
    await _storage.write(key: _kToken, value: r.accessToken);
    await _storage.write(key: _kExpiresAt, value: r.expiresAtUtc.toIso8601String());
    await _storage.write(key: _kUser, value: jsonEncode(r.user.toJson()));
  }

  Future<StoredSession?> read() async {
    final token = await _storage.read(key: _kToken);
    final exp = await _storage.read(key: _kExpiresAt);
    final user = await _storage.read(key: _kUser);
    if (token == null || exp == null || user == null) return null;
    return StoredSession(
      accessToken: token,
      expiresAtUtc: DateTime.parse(exp).toUtc(),
      user: UsuarioActual.fromJson(jsonDecode(user) as Map<String, dynamic>),
    );
  }

  Future<void> clear() async {
    await _storage.delete(key: _kToken);
    await _storage.delete(key: _kExpiresAt);
    await _storage.delete(key: _kUser);
  }
}
```

## 5. Interceptor de Dio

Responsabilidades:

| Situación | Comportamiento |
|---|---|
| Cualquier petición, salvo el login | Agrega `Authorization: Bearer <token>` si hay sesión |
| Token vencido localmente (con margen) antes de enviar | No envía la petición: cierra la sesión y redirige al login |
| **401** en una ruta distinta de `/api/auth/login` | Borra la sesión y redirige al login con el mensaje "Su sesión expiró. Inicie sesión de nuevo." |
| **401** en `/api/auth/login` | **No** es una sesión expirada: lo maneja el formulario ("Credenciales inválidas.") |
| **403** | Mantiene la sesión. Muestra **"No tiene permisos para realizar esta acción."** |
| **429** | Lee `Retry-After`. Para el login, lo maneja el formulario. Para un GET idempotente puede reintentar **una sola vez** si `Retry-After` ≤ 5 s. Si no, propaga el error con el tiempo de espera |
| Timeout de conexión, envío o recepción | Error tipado `NetworkFailure.timeout` |
| Sin conexión / host inalcanzable | Error tipado `NetworkFailure.unreachable` |
| 5xx | Error tipado `ServerFailure` sin el detalle técnico |

Configuración sugerida de Dio: `connectTimeout` 10 s, `receiveTimeout` 15 s, `sendTimeout` 10 s y `baseUrl: AppConfig.apiBaseUrl`.

**Logs:** si usa `LogInterceptor`, configúrelo con `requestHeader: false`, `requestBody: false` y `responseBody: false`, y actívelo solo en `kDebugMode`. Lo más seguro es un interceptor de log propio que registre solo el método, la ruta y el código de estado. **Nunca** registre `Authorization`, el cuerpo de `/api/auth/login` ni el `accessToken` de la respuesta.

```dart
// Boceto
class AuthInterceptor extends Interceptor {
  AuthInterceptor({required this.readSession, required this.onSessionExpired});

  /// Devuelve la sesión en memoria (no lee el disco en cada petición).
  final StoredSession? Function() readSession;

  /// Borra el almacenamiento y el estado. El router redirige al login por sí mismo.
  final Future<void> Function() onSessionExpired;

  static const _loginPath = '/api/auth/login';
  static const _margin = Duration(seconds: 60);

  bool _isLogin(RequestOptions o) => o.path.endsWith(_loginPath);

  @override
  Future<void> onRequest(RequestOptions options, RequestInterceptorHandler handler) async {
    if (_isLogin(options)) return handler.next(options);

    final session = readSession();
    if (session != null) {
      if (session.isExpired(margin: _margin)) {
        await onSessionExpired();
        return handler.reject(DioException(
          requestOptions: options,
          type: DioExceptionType.cancel,
          error: const SessionExpiredFailure(),
        ));
      }
      options.headers['Authorization'] = 'Bearer ${session.accessToken}';
    }
    handler.next(options);
  }

  @override
  Future<void> onError(DioException err, ErrorInterceptorHandler handler) async {
    final status = err.response?.statusCode;
    if (status == 401 && !_isLogin(err.requestOptions)) {
      await onSessionExpired();
      return handler.next(err.copyWith(error: const SessionExpiredFailure()));
    }
    handler.next(err); // 403, 429, red, etc.: los convierte ApiErrorMapper (§8)
  }
}

/// Retry-After: el contrato usa segundos. Por robustez, también se acepta una fecha HTTP.
Duration? parseRetryAfter(Headers headers) {
  final raw = headers.value('retry-after');
  if (raw == null) return null;
  final secs = int.tryParse(raw.trim());
  if (secs != null) return Duration(seconds: secs < 0 ? 0 : secs);
  try {
    final date = HttpDate.parse(raw); // dart:io
    final d = date.difference(DateTime.now().toUtc());
    return d.isNegative ? Duration.zero : d;
  } catch (_) {
    return null;
  }
}
```

Notas:
- Evite una dependencia circular, en la que el interceptor dependa del `Dio` que lo contiene. Por eso recibe callbacks y no el repositorio.
- Si varias peticiones reciben 401 a la vez, `onSessionExpired` debe ser **idempotente** (una sola navegación y un solo mensaje). Use un indicador "cerrando sesión" o un `QueuedInterceptor`.

## 6. Expiración del token

- El token dura 60 minutos (configurable en el servidor). **No hay refresh token**: al expirar, el usuario vuelve a iniciar sesión.
- El cliente **cierra la sesión de forma proactiva** con un **margen de 60 s** antes de `expiresAtUtc`, para no enviar peticiones con un token a punto de vencer. El servidor tolera 30 s de desfase de reloj (`ClockSkew`), pero el cliente no debe depender de esa tolerancia.
- Desfase del reloj del dispositivo: `expiresAtUtc` es una hora absoluta del servidor. Si el reloj del teléfono está adelantado o atrasado, el cálculo se desvía. Por eso, al recibir el login, calcule además `receivedAt + expiresInSeconds` con el reloj local y use **el menor** de los dos instantes como expiración efectiva.
- Programe un `Timer` hasta `expiraEfectiva - margen`. Cuando se cumpla, cierre la sesión y lleve al usuario al login con el mensaje "Su sesión expiró. Inicie sesión de nuevo.". Cancele el timer al cerrar sesión manualmente.
- Al volver del segundo plano (`AppLifecycleState.resumed`), vuelva a comprobar la expiración, porque los timers pueden retrasarse con la app suspendida.
- El 401 del servidor sigue siendo la señal definitiva (por ejemplo, si el usuario fue desactivado).
- No es necesario decodificar el JWT en el cliente: `expiresAtUtc` y `user` ya vienen en la respuesta. Si se decodifica para depurar, **no** se usa para decisiones de seguridad.

## 7. Navegación por rol con go_router

Rutas sugeridas:

| Ruta | Rol |
|---|---|
| `/login` | Anónimo |
| `/admin` (y subrutas) | Administrador |
| `/docente` (y subrutas) | Docente |
| `/estudiante` (y subrutas) | Estudiante |
| `/sin-permiso` | Cualquier rol autenticado (rol desconocido o acceso a una ruta ajena) |

Reglas del `redirect`:
1. Mientras se carga la sesión desde el almacenamiento, muestre un splash (sin redirigir).
2. Sin sesión, cualquier ruta que no sea `/login` redirige a `/login`.
3. Con sesión en `/login`, redirige a la ruta de inicio de su rol.
4. Con sesión en la ruta de otro rol, redirige a la ruta de inicio de su rol (o a `/sin-permiso`).
5. Use `refreshListenable` (o un `ref.listen` sobre el estado de sesión) para que el router reaccione al login, al logout y a la expiración.

> **El rol en la UI es solo de presentación.** Ocultar pantallas o botones mejora la experiencia, pero **no protege nada**. La seguridad real está en la API: cada endpoint valida el token y el rol, y responde 401 o 403. La app siempre debe manejar 403 aunque "no debería ocurrir".

## 8. Mapeo de ProblemDetails a mensajes de usuario

| Estado | Contexto | Mensaje al usuario (español) | Acción |
|---|---|---|---|
| 400 con `errors` | Formularios | Mensaje por campo; si no se puede asociar a un campo: "Revise los datos ingresados." | Marca los campos |
| 400 sin `errors` | General | "La solicitud no es válida." | — |
| 401 | `/api/auth/login` | "Credenciales inválidas." | Limpia la contraseña |
| 401 | Cualquier otra ruta | "Su sesión expiró. Inicie sesión de nuevo." | Borra la sesión y va a `/login` |
| 403 | Cualquiera | "No tiene permisos para realizar esta acción." | Mantiene la sesión |
| 404 | Cualquiera | "No se encontró el recurso solicitado." | — |
| 429 | Login | "Demasiados intentos. Intente más tarde." y "Podrá intentarlo de nuevo en N s." | Deshabilita el botón N s |
| 429 | Otras | "Demasiadas solicitudes. Espere N s e intente de nuevo." | Reintento manual (o uno automático si N ≤ 5 en un GET) |
| 500 / 503 / otros 5xx | Cualquiera | "Ocurrió un error en el servidor. Intente más tarde." | No muestra `detail` ni `traceId` en la UI (puede ofrecer "copiar código de soporte" con el `traceId` si existe) |
| Timeout | Cualquiera | "El servidor tardó demasiado en responder. Intente de nuevo." | — |
| Sin conexión | Cualquiera | "No se pudo conectar con el servidor. Verifique su conexión e intente de nuevo." | — |
| Respuesta no JSON o malformada | Cualquiera | "Ocurrió un error inesperado." | Registra solo el código y la ruta |

```dart
// Boceto
sealed class ApiFailure { const ApiFailure(this.mensaje); final String mensaje; }
class ValidationFailure extends ApiFailure {
  const ValidationFailure(super.mensaje, this.campos);
  final Map<String, List<String>> campos; // claves normalizadas a minúsculas
}
class InvalidCredentialsFailure extends ApiFailure { const InvalidCredentialsFailure() : super('Credenciales inválidas.'); }
class SessionExpiredFailure extends ApiFailure { const SessionExpiredFailure() : super('Su sesión expiró. Inicie sesión de nuevo.'); }
class ForbiddenFailure extends ApiFailure { const ForbiddenFailure() : super('No tiene permisos para realizar esta acción.'); }
class TooManyRequestsFailure extends ApiFailure {
  const TooManyRequestsFailure(this.retryAfter) : super('Demasiados intentos. Intente más tarde.');
  final Duration? retryAfter;
}
class NetworkFailure extends ApiFailure { const NetworkFailure(super.mensaje); }
class ServerFailure extends ApiFailure { const ServerFailure() : super('Ocurrió un error en el servidor. Intente más tarde.'); }
```

## 9. Modelos (bocetos)

```dart
enum Rol {
  administrador('Administrador'),
  docente('Docente'),
  estudiante('Estudiante');

  const Rol(this.valorApi);
  final String valorApi; // valores exactos del contrato, sensibles a mayúsculas

  static Rol? fromApi(String? v) {
    for (final r in Rol.values) {
      if (r.valorApi == v) return r;
    }
    return null; // rol desconocido: tratar como sin permisos (ruta /sin-permiso)
  }
}

DateTime _utc(String s) => DateTime.parse(s).toUtc(); // "2026-11-11T19:00:00Z"
DateTime? _utcOrNull(Object? s) => s == null ? null : _utc(s as String);

class LoginRequest {
  const LoginRequest({required this.email, required this.password});
  final String email;
  final String password;

  Map<String, dynamic> toJson() => {'email': email.trim(), 'password': password};

  @override
  String toString() => 'LoginRequest(email: ***, password: ***)'; // nunca exponer
}

class UsuarioActual {
  const UsuarioActual({
    required this.id,
    required this.email,
    required this.nombreCompleto,
    required this.rol,
  });
  final int id;
  final String email;
  final String nombreCompleto;
  final Rol? rol; // null = valor no reconocido

  factory UsuarioActual.fromJson(Map<String, dynamic> j) => UsuarioActual(
        id: j['id'] as int,
        email: j['email'] as String,
        nombreCompleto: j['nombreCompleto'] as String,
        rol: Rol.fromApi(j['rol'] as String?),
      );

  Map<String, dynamic> toJson() =>
      {'id': id, 'email': email, 'nombreCompleto': nombreCompleto, 'rol': rol?.valorApi};
}

class LoginResponse {
  const LoginResponse({
    required this.accessToken,
    required this.tokenType,
    required this.expiresAtUtc,
    required this.expiresInSeconds,
    required this.user,
  });
  final String accessToken;
  final String tokenType; // "Bearer"
  final DateTime expiresAtUtc;
  final int expiresInSeconds;
  final UsuarioActual user;

  factory LoginResponse.fromJson(Map<String, dynamic> j) => LoginResponse(
        accessToken: j['accessToken'] as String,
        tokenType: j['tokenType'] as String,
        expiresAtUtc: _utc(j['expiresAtUtc'] as String),
        expiresInSeconds: j['expiresInSeconds'] as int,
        user: UsuarioActual.fromJson(j['user'] as Map<String, dynamic>),
      );

  /// Expiración efectiva: la menor entre la del servidor y la calculada con el reloj local (§6).
  DateTime expiracionEfectiva(DateTime recibidoUtc) {
    final local = recibidoUtc.add(Duration(seconds: expiresInSeconds));
    return local.isBefore(expiresAtUtc) ? local : expiresAtUtc;
  }

  @override
  String toString() => 'LoginResponse(user: ${user.id}, expiresAtUtc: $expiresAtUtc)'; // sin token
}

class DocentePerfil {
  const DocentePerfil({required this.id, required this.codigoEmpleado, required this.departamento});
  final int id;
  final String codigoEmpleado;
  final String? departamento;
  factory DocentePerfil.fromJson(Map<String, dynamic> j) => DocentePerfil(
        id: j['id'] as int,
        codigoEmpleado: j['codigoEmpleado'] as String,
        departamento: j['departamento'] as String?,
      );
}

/// El contrato no detalla los campos de `estudiante`; se conserva el JSON hasta que se defina.
class EstudiantePerfil {
  const EstudiantePerfil({required this.id, required this.raw});
  final int id;
  final Map<String, dynamic> raw;
  factory EstudiantePerfil.fromJson(Map<String, dynamic> j) =>
      EstudiantePerfil(id: j['id'] as int, raw: j);
}

class PerfilResponse {
  const PerfilResponse({
    required this.id,
    required this.email,
    required this.nombreCompleto,
    required this.rol,
    required this.activo,
    required this.ultimoAccesoUtc,
    required this.docente,
    required this.estudiante,
  });
  final int id;
  final String email;
  final String nombreCompleto;
  final Rol? rol;
  final bool activo;
  final DateTime? ultimoAccesoUtc;
  final DocentePerfil? docente;       // null si no aplica
  final EstudiantePerfil? estudiante; // null si no aplica

  factory PerfilResponse.fromJson(Map<String, dynamic> j) => PerfilResponse(
        id: j['id'] as int,
        email: j['email'] as String,
        nombreCompleto: j['nombreCompleto'] as String,
        rol: Rol.fromApi(j['rol'] as String?),
        activo: j['activo'] as bool,
        ultimoAccesoUtc: _utcOrNull(j['ultimoAccesoUtc']),
        docente: j['docente'] == null ? null : DocentePerfil.fromJson(j['docente'] as Map<String, dynamic>),
        estudiante: j['estudiante'] == null ? null : EstudiantePerfil.fromJson(j['estudiante'] as Map<String, dynamic>),
      );
}

class StoredSession {
  const StoredSession({required this.accessToken, required this.expiresAtUtc, required this.user});
  final String accessToken;
  final DateTime expiresAtUtc; // ya es la expiración efectiva
  final UsuarioActual user;

  bool isExpired({Duration margin = Duration.zero, DateTime? nowUtc}) =>
      !(nowUtc ?? DateTime.now().toUtc()).isBefore(expiresAtUtc.subtract(margin));

  @override
  String toString() => 'StoredSession(user: ${user.id}, expiresAtUtc: $expiresAtUtc)'; // sin token
}
```

Para mostrar fechas, conviértalas a la hora local con `.toLocal()` **solo en la UI**. La lógica siempre trabaja en UTC.

## 10. Repositorio (interfaz)

```dart
abstract interface class AuthRepository {
  /// 200 → LoginResponse. Lanza InvalidCredentialsFailure (401), ValidationFailure (400),
  /// TooManyRequestsFailure (429, con retryAfter), NetworkFailure o ServerFailure.
  Future<LoginResponse> login(LoginRequest request);

  /// GET /api/auth/me. Un 401 lanza SessionExpiredFailure.
  Future<PerfilResponse> me();

  /// Sesión guardada en flutter_secure_storage (o null).
  Future<StoredSession?> restoreSession();

  Future<void> saveSession(StoredSession session);

  /// Cierre de sesión local: el contrato no define un endpoint de logout.
  Future<void> clearSession();
}
```

## 11. Estado de sesión con Riverpod (boceto)

```dart
sealed class SessionState { const SessionState(); }
class SessionLoading extends SessionState { const SessionLoading(); }
class SessionUnauthenticated extends SessionState {
  const SessionUnauthenticated({this.motivo});
  final String? motivo; // p. ej. "Su sesión expiró. Inicie sesión de nuevo."
}
class SessionAuthenticated extends SessionState {
  const SessionAuthenticated(this.session);
  final StoredSession session;
}

class SessionController extends Notifier<SessionState> {
  static const margen = Duration(seconds: 60);
  Timer? _timer;
  bool _cerrando = false;

  AuthRepository get _repo => ref.read(authRepositoryProvider);

  @override
  SessionState build() {
    ref.onDispose(() => _timer?.cancel());
    Future.microtask(_restore);
    return const SessionLoading();
  }

  StoredSession? get current =>
      switch (state) { SessionAuthenticated(:final session) => session, _ => null };

  Future<void> _restore() async {
    final s = await _repo.restoreSession();
    if (s == null || s.isExpired(margin: margen)) {
      await _repo.clearSession();
      state = const SessionUnauthenticated();
      return;
    }
    _activar(s);
  }

  Future<void> login(String email, String password) async {
    final recibido = DateTime.now().toUtc();
    final r = await _repo.login(LoginRequest(email: email, password: password)); // los errores van al formulario
    final s = StoredSession(
      accessToken: r.accessToken,
      expiresAtUtc: r.expiracionEfectiva(recibido),
      user: r.user,
    );
    await _repo.saveSession(s);
    _activar(s);
  }

  void _activar(StoredSession s) {
    _timer?.cancel();
    final espera = s.expiresAtUtc.subtract(margen).difference(DateTime.now().toUtc());
    _timer = Timer(espera.isNegative ? Duration.zero : espera,
        () => logout(motivo: 'Su sesión expiró. Inicie sesión de nuevo.'));
    state = SessionAuthenticated(s);
  }

  /// Idempotente: varias respuestas 401 simultáneas producen un solo cierre.
  Future<void> logout({String? motivo}) async {
    if (_cerrando) return;
    _cerrando = true;
    try {
      _timer?.cancel();
      await _repo.clearSession();
      state = SessionUnauthenticated(motivo: motivo);
    } finally {
      _cerrando = false;
    }
  }

  /// Llamar desde un WidgetsBindingObserver en AppLifecycleState.resumed.
  void verificarExpiracion() {
    final s = current;
    if (s != null && s.isExpired(margin: margen)) {
      logout(motivo: 'Su sesión expiró. Inicie sesión de nuevo.');
    }
  }
}

final sessionControllerProvider =
    NotifierProvider<SessionController, SessionState>(SessionController.new);

// Dio + interceptor
final dioProvider = Provider<Dio>((ref) {
  final dio = Dio(BaseOptions(
    baseUrl: AppConfig.apiBaseUrl,
    connectTimeout: const Duration(seconds: 10),
    receiveTimeout: const Duration(seconds: 15),
    sendTimeout: const Duration(seconds: 10),
    headers: {'Accept': 'application/json'},
  ));
  dio.interceptors.add(AuthInterceptor(
    readSession: () => ref.read(sessionControllerProvider.notifier).current,
    onSessionExpired: () => ref
        .read(sessionControllerProvider.notifier)
        .logout(motivo: 'Su sesión expiró. Inicie sesión de nuevo.'),
  ));
  return dio;
});

// go_router con protección de rutas
String rutaInicio(Rol? rol) => switch (rol) {
      Rol.administrador => '/admin',
      Rol.docente => '/docente',
      Rol.estudiante => '/estudiante',
      null => '/sin-permiso',
    };

String? redirectPorRol(SessionState s, String location) {
  final enLogin = location == '/login';
  return switch (s) {
    SessionLoading() => null, // splash
    SessionUnauthenticated() => enLogin ? null : '/login',
    SessionAuthenticated(:final session) => () {
        final inicio = rutaInicio(session.user.rol);
        if (enLogin) return inicio;
        const prefijos = ['/admin', '/docente', '/estudiante'];
        final ajena = prefijos.any((p) => location.startsWith(p)) && !location.startsWith(inicio);
        return ajena ? inicio : null;
      }(),
  };
}
```

Nota sobre el ciclo entre `dioProvider` y `sessionControllerProvider` (Dio → sesión → repositorio → Dio): las lecturas dentro de los callbacks son perezosas (`ref.read` al ejecutarse), así que no se crea un ciclo al construir. Verifíquelo en las pruebas. Si aparece un error de dependencia circular, separe el almacén de la sesión en memoria en su propio provider.

## 12. Checklist de pruebas

### flutter-dev (pruebas unitarias o de widgets, sin red real)
- [ ] `LoginResponse.fromJson` y `PerfilResponse.fromJson` parsean los ejemplos del contrato. Las fechas quedan con `isUtc == true`.
- [ ] `Rol.fromApi` acepta solo `Administrador`, `Docente` y `Estudiante` exactos. `docente` (minúsculas) o un valor desconocido devuelve `null`.
- [ ] `PerfilResponse` con `docente: null` / `estudiante: null` no falla.
- [ ] `toString()` de `LoginRequest`, `LoginResponse` y `StoredSession` no contiene la contraseña ni el token.
- [ ] El interceptor agrega `Authorization: Bearer …` a las rutas protegidas y **no** al login.
- [ ] Un 401 en una ruta protegida borra el almacenamiento, deja el estado `SessionUnauthenticated` y el router lleva a `/login`.
- [ ] Un 401 en el login **no** dispara un cierre de sesión y muestra "Credenciales inválidas.".
- [ ] Un 403 mantiene la sesión y muestra "No tiene permisos para realizar esta acción.".
- [ ] Un 429 con `Retry-After: 30` deshabilita el botón unos 30 s y muestra la cuenta regresiva. Sin la cabecera, se muestra solo el mensaje genérico.
- [ ] `parseRetryAfter` acepta segundos y una fecha HTTP, e ignora valores inválidos.
- [ ] Timeout y sin conexión muestran sus mensajes. El formulario conserva el email.
- [ ] Una sesión guardada y vencida (con margen) se borra al arrancar y la app va a `/login`.
- [ ] El timer de expiración cierra la sesión en `expiraEfectiva - 60 s` (con `fakeAsync`).
- [ ] La expiración efectiva usa el mínimo entre `expiresAtUtc` y `recibido + expiresInSeconds` (simular un reloj desfasado).
- [ ] Tres 401 simultáneos producen un solo cierre de sesión y una sola navegación.
- [ ] Redirecciones: un Docente que entra en `/admin` va a `/docente`. Sin sesión, `/docente` va a `/login`. Con sesión, `/login` va a la ruta de inicio de su rol.
- [ ] El logout manual borra todas las claves de `flutter_secure_storage` (mock del storage).
- [ ] No hay usos de `SharedPreferences` para el token (revisión de código o búsqueda con grep).

### qa-tester (además de lo anterior)
- [ ] Revisar que ningún log (`print`, `debugPrint`, `LogInterceptor`) contenga `Authorization`, `accessToken` ni `password`.
- [ ] Verificar que el `network_security_config` existe **solo** en `src/debug` y que el manifiesto `main` no tiene `usesCleartextTraffic="true"`.
- [ ] Verificar que la URL base se toma de `--dart-define` y no está escrita a mano en los servicios.
- [ ] Los mensajes del 401 y del 429 en el login son idénticos para un correo existente, uno inexistente, un usuario inactivo y una cuenta bloqueada.
- [ ] La UI muestra el distintivo "Datos simulados" donde haya datos de los simuladores de Canvas o Zoom, y ningún texto afirma una integración real.
- [ ] Prueba manual en el emulador **solo** con un AVD exclusivo de AulaCheck autorizado por el usuario: login de cada rol, navegación, acceso cruzado (403), expiración (con `Jwt:ExpirationMinutes` reducido en el entorno local) y el bloqueo después de 5 intentos fallidos.
