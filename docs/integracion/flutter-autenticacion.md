# Guía de autenticación y ciclo de vida de la sesión para el cliente Flutter

Destinatarios: agente `flutter-dev` (implementación, Fase 10) y `qa-tester` (pruebas).
Fuente de verdad: [`docs/contrato-api.md`](../contrato-api.md), secciones "Fase 3" (con sus "Precisiones") y "Fase 4 (parte A)". La parte A de la Fase 4 **sustituye** las precisiones de la Fase 3 sobre el usuario desactivado y el cierre de sesión solo local. Esta guía **no** cambia el contrato. Si encuentra una diferencia, prevalece el contrato. Repórtela al coordinador.

Stack previsto (ver `docs/plan-desarrollo.md`): Riverpod, Dio, go_router, flutter_secure_storage.

> La app consume **solo la API de AulaCheck**. Canvas y Zoom son **simuladores** del backend. No existe una integración real, y la app nunca se conecta a ellos.

Los bloques de Dart de este documento son **bocetos**. Sirven de orientación y no se copiaron de código compilado. Ajuste las versiones de los paquetes y las APIs exactas al implementarlos.

### Resumen del ciclo de vida

```text
             login 200                       logout / logout-all (204, 401 o red*)
 [Sin sesión] ─────────► [Sesión activa] ─────────────────────────────────────► [Sin sesión]
      ▲                    │      │                                                ▲
      │                    │      └─ 401 en cualquier endpoint protegido ──────────┤  "Su sesión ha finalizado.
      │                    │         (expiró, revocada, logout-all en otro          │   Inicie sesión nuevamente."
      │                    │          dispositivo, usuario desactivado)             │
      │                    └──── expiración local (expiresAtUtc - 60 s) ────────────┘  "Su sesión expiró.
      │                                                                                 Inicie sesión nuevamente."
      └── 400 / 401 / 429 en el login: se queda en el formulario

 403, 404, 409, 422, 429 fuera del login, 5xx y errores de red NO cierran la sesión.
 * logout-all con error de red o 5xx: la sesión local se conserva y se ofrece reintentar (§8.3).
```

Mensajes de sesión (constantes únicas en el código):

```dart
const kMsgSesionFinalizada = 'Su sesión ha finalizado. Inicie sesión nuevamente.'; // 401 del servidor
const kMsgSesionExpirada   = 'Su sesión expiró. Inicie sesión nuevamente.';        // expiración local
```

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

## 3. Inicio de sesión

Sin cambios de comportamiento respecto de la Fase 3. La única novedad de la Fase 4 es que el token incluye el claim `sst` (sello de seguridad). **El cliente no lo lee ni lo usa**: el JWT es opaco para la app.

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
| **200** | Credenciales válidas, usuario activo y no bloqueado | Guarda la sesión (§4), programa el cierre por expiración (§7) y navega según el rol (§11) | — |
| **400** | Falta un campo, el formato es inválido o se supera una longitud | Muestra los errores de cada campo a partir de `errors` cuando sea posible (§15) | "Revise los datos ingresados." y el detalle de cada campo |
| **401** | Correo inexistente, contraseña incorrecta o usuario inactivo | **No** borra ninguna sesión (no la hay) ni redirige. Limpia solo el campo de contraseña | **"Credenciales inválidas."** |
| **429** | Límite por IP superado o cuenta bloqueada temporalmente. Trae `Retry-After` en **segundos enteros** | Deshabilita el botón durante `Retry-After` segundos y muestra la cuenta regresiva. **No** reintenta automáticamente | "Demasiados intentos. Intente más tarde." y, si hay `Retry-After`, "Podrá intentarlo de nuevo en N s." |
| Red / timeout | Sin respuesta | Mantiene los datos del formulario (salvo la contraseña si así se decide) | "No se pudo conectar con el servidor. Verifique su conexión e intente de nuevo." |
| 5xx | Error del servidor | Mantiene el formulario y permite reintentar | "Ocurrió un error en el servidor. Intente más tarde." |

Secuencia de bloqueo (contrato): la 5.ª contraseña incorrecta consecutiva responde **401** y bloquea la cuenta; los intentos siguientes responden **429** hasta que vence el bloqueo (15 min por defecto). La app no cuenta intentos por su cuenta: se guía solo por el código y `Retry-After`.

Reglas de privacidad en la UI:
- **Nunca** indique si el correo existe, si la cuenta está inactiva o si está bloqueada. El 401 es siempre "Credenciales inválidas.", y el 429 no distingue entre el límite por IP y el bloqueo de la cuenta.
- Un usuario **desactivado** que intenta iniciar sesión recibe "Credenciales inválidas.", igual que una contraseña incorrecta. Es intencional.
- No muestre el `detail` del servidor de forma literal si no está en la tabla del §15. Use el mensaje mapeado.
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

### Ejemplos de error (ProblemDetails, RFC 9457)

Según las "Precisiones" del contrato, el mensaje para el usuario va en **`detail`**; `title` es la descripción estándar del código HTTP. Puede venir `traceId`. El cliente debe tolerar que falte cualquier campo.

```json
// 401 de login
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2", "title": "Unauthorized", "status": 401,
  "detail": "Credenciales inválidas.", "traceId": "00-…" }
```

```json
// 429 (cabecera: Retry-After: 60)
{ "title": "Too Many Requests", "status": 429, "detail": "Demasiados intentos. Intente más tarde." }
```

```json
// 400 de validación (ValidationProblemDetails; las claves de errors son los nombres de las propiedades)
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "email": ["El correo no tiene un formato válido."] }
}
```

> Compare las claves de `errors` sin distinguir mayúsculas (`email` / `Email`) por robustez.

## 4. Almacenamiento del token

- Use **`flutter_secure_storage`**, que en Android guarda los datos cifrados con claves del Keystore.
- **Nunca** guarde el token en `SharedPreferences`, en archivos, en la base de datos local ni en el estado persistido de Riverpod.
- **Nunca** escriba en logs, `print`, `debugPrint`, Crashlytics ni mensajes de error el token, la contraseña, la cabecera `Authorization` ni el cuerpo del login.
- Guarde solo lo necesario: `accessToken`, la expiración efectiva (ISO-8601, §7) y, opcionalmente, el `user` serializado para pintar la UI sin red. El rol guardado es **solo de presentación**.
- **Todo cierre de sesión** (manual, logout-all, 401 del servidor o expiración local) borra **todas** las claves de la sesión e invalida el estado en memoria, incluidos los datos cacheados del usuario anterior (§10).
- Al arrancar la app: lea el almacenamiento. Si no hay token o ya expiró (aplicando el margen del §7), bórrelo y vaya al login. Si es válido, llame a `GET /api/auth/me` para confirmar la sesión:
  - **200**: sesión confirmada (actualice el `user` en memoria si cambió).
  - **401**: la sesión ya no es válida (revocada, logout-all en otro dispositivo, usuario desactivado o token anterior a la Fase 4 sin `sst`). Cierre la sesión con `kMsgSesionFinalizada`.
  - **5xx, timeout o sin red**: **no** borre la sesión. Muestre el error con un botón "Reintentar" (o entre en modo sin conexión con el `user` guardado, si la pantalla lo permite).

```dart
// Boceto
const _kToken = 'aulacheck.accessToken';
const _kExpiresAt = 'aulacheck.expiresAtUtc';
const _kUser = 'aulacheck.user';

class SecureSessionStorage {
  SecureSessionStorage(this._storage);
  final FlutterSecureStorage _storage;

  Future<void> save(StoredSession s) async {
    await _storage.write(key: _kToken, value: s.accessToken);
    await _storage.write(key: _kExpiresAt, value: s.expiresAtUtc.toIso8601String());
    await _storage.write(key: _kUser, value: jsonEncode(s.user.toJson()));
  }

  Future<StoredSession?> read() async {
    final token = await _storage.read(key: _kToken);
    final exp = await _storage.read(key: _kExpiresAt);
    final user = await _storage.read(key: _kUser);
    if (token == null || exp == null || user == null) return null; // sesión incompleta = sin sesión
    return StoredSession(
      accessToken: token,
      expiresAtUtc: DateTime.parse(exp).toUtc(),
      user: UsuarioActual.fromJson(jsonDecode(user) as Map<String, dynamic>),
    );
  }

  /// Borra cada clave. Debe ser seguro llamarlo varias veces seguidas.
  Future<void> clear() async {
    await _storage.delete(key: _kToken);
    await _storage.delete(key: _kExpiresAt);
    await _storage.delete(key: _kUser);
  }
}
```

## 5. Validación de sesión en el servidor (qué cambia en la Fase 4)

Desde la Fase 4, **cada** petición autenticada se valida contra la base de datos además de la firma y la vigencia. El servidor responde **401** con el mismo ProblemDetails ("Se requiere un token de acceso válido.") y `WWW-Authenticate: Bearer` si:

1. el usuario ya no existe;
2. el usuario está **inactivo** (en **todos** los endpoints protegidos, no solo en `/me`);
3. el sello de seguridad del token (`sst`) ya no coincide, porque el usuario usó **logout-all**;
4. el token concreto fue revocado con **logout**;
5. y, como antes, si el token falta, está manipulado o expiró.

Consecuencias para la app:
- Un token puede dejar de servir **antes** de `expiresAtUtc`. El timer local (§7) no basta: el **401 del servidor** es la señal definitiva.
- La app **no puede ni debe** distinguir el motivo. Todos estos casos se tratan igual: borrar la sesión, ir a `/login` y mostrar `kMsgSesionFinalizada`.
- No use el contenido de `WWW-Authenticate` (por ejemplo, un posible `error_description`) para elegir mensajes distintos.
- Los tokens emitidos antes de la Fase 4 no tienen `sst` y se rechazan con 401: tras actualizar el backend, la primera petición de una sesión guardada lleva al login. Es el comportamiento esperado.

## 6. Interceptor de Dio

Responsabilidades:

| Situación | Comportamiento |
|---|---|
| Cualquier petición, salvo el login y las marcadas con `skipAuth` | Agrega `Authorization: Bearer <token>` si hay sesión, recuerda **qué token se usó** (`extra`) y asocia el `CancelToken` de la sesión |
| `POST /api/auth/logout` y `/logout-all` | Las envía el repositorio con el token explícito y `skipAuth: true`. El interceptor **no** cierra la sesión por sus 401: lo decide el controlador (§8) |
| Token vencido localmente (con margen) antes de enviar | No envía la petición: cierra la sesión con `kMsgSesionExpirada` |
| **401** en una ruta protegida | Si el token usado **es el de la sesión actual**, cierra la sesión con `kMsgSesionFinalizada`. Si es un token anterior (respuesta tardía de otra sesión), lo ignora (§10) |
| **401** en `/api/auth/login` | **No** es un problema de sesión: lo maneja el formulario ("Credenciales inválidas.") |
| **403** | Mantiene la sesión. Muestra "No tiene permisos para realizar esta acción." |
| **429** | Lee `Retry-After`. Para el login, lo maneja el formulario. Para un GET puede reintentar **una sola vez** si `Retry-After` ≤ 5 s. Nunca reintenta escrituras automáticamente |
| **5xx** | **Mantiene la sesión.** Error tipado `ServerFailure`; la pantalla ofrece reintentar |
| Timeout / sin conexión | **Mantiene la sesión.** `NetworkFailure`. No reintenta escrituras (POST/PUT/PATCH/DELETE) automáticamente |
| Petición cancelada por cierre de sesión | `DioExceptionType.cancel`: la UI **no** muestra error (la pantalla ya se está desmontando) |

Configuración sugerida de Dio: `connectTimeout` 10 s, `receiveTimeout` 15 s, `sendTimeout` 10 s y `baseUrl: AppConfig.apiBaseUrl`.

**Logs:** si usa `LogInterceptor`, configúrelo con `requestHeader: false`, `requestBody: false` y `responseBody: false`, y actívelo solo en `kDebugMode`. Lo más seguro es un interceptor de log propio que registre solo el método, la ruta y el código de estado. **Nunca** registre `Authorization`, el cuerpo de `/api/auth/login` ni el `accessToken` de la respuesta.

```dart
// Boceto
const kSkipAuth = 'aulacheck.skipAuth';
const _kTokenUsado = 'aulacheck.tokenUsado';

class AuthInterceptor extends Interceptor {
  AuthInterceptor({
    required this.readSession,
    required this.sessionCancelToken,
    required this.onUnauthorized,
    required this.onLocalExpiry,
  });

  /// Sesión en memoria (no lee el disco en cada petición).
  final StoredSession? Function() readSession;

  /// CancelToken de la sesión actual: se cancela al cerrar sesión (§10).
  final CancelToken Function() sessionCancelToken;

  /// Recibe el token con el que se hizo la petición que respondió 401.
  final Future<void> Function(String tokenUsado) onUnauthorized;

  final Future<void> Function() onLocalExpiry;

  static const _loginPath = '/api/auth/login';
  static const _margin = Duration(seconds: 60);

  bool _isLogin(RequestOptions o) => o.path.endsWith(_loginPath);
  bool _skip(RequestOptions o) => _isLogin(o) || o.extra[kSkipAuth] == true;

  @override
  Future<void> onRequest(RequestOptions options, RequestInterceptorHandler handler) async {
    if (_skip(options)) return handler.next(options);

    final session = readSession();
    if (session == null) return handler.next(options); // el servidor responderá 401; no hay sesión que cerrar

    if (session.isExpired(margin: _margin)) {
      await onLocalExpiry();
      return handler.reject(DioException(
        requestOptions: options,
        type: DioExceptionType.cancel,
        error: const SessionExpiredFailure(),
      ));
    }
    options.headers['Authorization'] = 'Bearer ${session.accessToken}';
    options.extra[_kTokenUsado] = session.accessToken;
    options.cancelToken ??= sessionCancelToken();
    handler.next(options);
  }

  @override
  Future<void> onError(DioException err, ErrorInterceptorHandler handler) async {
    final o = err.requestOptions;
    if (err.response?.statusCode == 401 && !_skip(o)) {
      final usado = o.extra[_kTokenUsado] as String?;
      if (usado != null) await onUnauthorized(usado); // el controlador ignora tokens anteriores
      return handler.next(err.copyWith(error: const SessionEndedFailure()));
    }
    handler.next(err); // 403, 429, 5xx, red: los convierte ApiErrorMapper (§15). NUNCA cierran la sesión
  }
}

/// Retry-After: el contrato usa segundos enteros. Por robustez, también se acepta una fecha HTTP.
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
- Guardar el token usado en `extra` es lo que permite que una respuesta 401 tardía de una sesión anterior no cierre una sesión nueva (§10).

## 7. Expiración del token

- El token dura 60 minutos (configurable en el servidor). **No hay refresh token**: al expirar, el usuario vuelve a iniciar sesión.
- El cliente **cierra la sesión de forma proactiva** con un **margen de 60 s** antes de la expiración efectiva, para no enviar peticiones con un token a punto de vencer. El servidor tolera 30 s de desfase de reloj (`ClockSkew`), pero el cliente no debe depender de esa tolerancia.
- **Expiración efectiva**: `expiresAtUtc` es una hora absoluta del servidor. Si el reloj del teléfono está adelantado o atrasado, el cálculo se desvía. Por eso, al recibir el login, calcule además `recibidoUtc + expiresInSeconds` con el reloj local y use **el menor** de los dos instantes. Es lo que se guarda en el almacenamiento.
- Programe un `Timer` hasta `expiraEfectiva - margen`. Cuando se cumpla, cierre la sesión **solo localmente** (no hace falta llamar a `/logout`: el token está por vencer) y lleve al usuario al login con `kMsgSesionExpirada`. Cancele el timer en cualquier cierre de sesión.
- Al volver del segundo plano (`AppLifecycleState.resumed`), vuelva a comprobar la expiración, porque los timers pueden retrasarse con la app suspendida.
- La expiración local es una optimización. **El 401 del servidor sigue siendo la señal definitiva** (revocación, logout-all, usuario desactivado; ver §5 y §9).
- No es necesario decodificar el JWT en el cliente: `expiresAtUtc` y `user` ya vienen en la respuesta. Si se decodifica para depurar, **no** se usa para decisiones de seguridad (tampoco el claim `sst`).

## 8. Cierre de sesión

### 8.1 Endpoints (contrato, Fase 4 parte A)

| Endpoint | Efecto en el servidor | Respuestas |
|---|---|---|
| `POST /api/auth/logout` | Revoca **solo el token actual** (su `jti`) | **204** sin cuerpo · **401** si el token es inválido o ya estaba revocado |
| `POST /api/auth/logout-all` | Rota el sello de seguridad: invalida **todos** los tokens del usuario, **incluido el actual** | **204** sin cuerpo · **401** si el token es inválido |

Ambos requieren `Authorization: Bearer <token>`, no llevan cuerpo y los puede usar cualquier rol.

### 8.2 "Cerrar sesión" (este dispositivo)

Regla del contrato: **llamar a `POST /api/auth/logout` y borrar el token local SIEMPRE**, con 204, 401, 5xx, timeout o sin red.

Orden recomendado (la UI no espera a la red):
1. Capturar el token actual en una variable.
2. Cerrar la sesión local: cancelar el timer, cancelar las peticiones en curso, pasar el estado a `SessionUnauthenticated` (el router lleva a `/login`) y borrar el almacenamiento.
3. Enviar `POST /api/auth/logout` con el token capturado, `skipAuth: true` y un timeout corto (5 s), **sin bloquear la UI**. El resultado se ignora: si no llegó al servidor, el token sigue siendo válido allí hasta su `exp` (máximo 60 min), pero ya no existe en el dispositivo.

Sin mensaje en el login (fue una acción del usuario). Opcionalmente, un `SnackBar` "Sesión cerrada.".

### 8.3 "Cerrar sesión en todos los dispositivos"

`POST /api/auth/logout-all`. Aquí el resultado **sí importa**, porque el usuario quiere estar seguro de que los demás dispositivos quedaron fuera:

| Resultado | Qué hace la app | Mensaje |
|---|---|---|
| **204** | Cierra la sesión local (el token actual ya no sirve) | "Se cerró la sesión en todos los dispositivos." |
| **401** | El token ya no servía. Cierra la sesión local | `kMsgSesionFinalizada` |
| **5xx, timeout o sin red** | **Conserva** la sesión local, porque no hay confirmación de que los demás dispositivos se cerraran. Permite reintentar | "No se pudo cerrar la sesión en todos los dispositivos. Intente de nuevo." |

- Pida confirmación antes de llamarlo ("Se cerrará la sesión en todos sus dispositivos, incluido este.").
- Deshabilite el botón mientras la petición está en curso y muestre un indicador.
- Si la respuesta se pierde (timeout) pero el servidor sí rotó el sello, la siguiente petición recibirá 401 y la sesión se cerrará por la vía normal (§9). No hay estado inconsistente.
- La conservación de la sesión ante un fallo es una decisión del cliente que el contrato no fija (ver observaciones al coordinador).

### 8.4 Repositorio y controlador (bocetos)

```dart
/// Resultado de una llamada de cierre en el servidor. Nunca contiene el token.
enum CierreRemoto { confirmado, tokenYaInvalido, sinConfirmar }

class ApiAuthRepository implements AuthRepository {
  ApiAuthRepository(this._dio, this._storage);
  final Dio _dio;
  final SecureSessionStorage _storage;

  static const _timeoutCierre = Duration(seconds: 5);

  Options _conToken(String token) => Options(
        headers: {'Authorization': 'Bearer $token'},
        extra: {kSkipAuth: true}, // el interceptor no agrega token ni cierra la sesión por su 401
        sendTimeout: _timeoutCierre,
        receiveTimeout: _timeoutCierre,
      );

  Future<CierreRemoto> _cerrarEnServidor(String path, String token) async {
    try {
      await _dio.post<void>(path, options: _conToken(token)).timeout(_timeoutCierre);
      return CierreRemoto.confirmado; // 204
    } on DioException catch (e) {
      return e.response?.statusCode == 401
          ? CierreRemoto.tokenYaInvalido
          : CierreRemoto.sinConfirmar; // red, timeout, 5xx u otro código
    } on TimeoutException {
      return CierreRemoto.sinConfirmar;
    }
  }

  /// POST /api/auth/logout. No lanza excepciones.
  @override
  Future<CierreRemoto> logout(String accessToken) =>
      _cerrarEnServidor('/api/auth/logout', accessToken);

  /// POST /api/auth/logout-all. No lanza excepciones.
  @override
  Future<CierreRemoto> logoutAll(String accessToken) =>
      _cerrarEnServidor('/api/auth/logout-all', accessToken);

  @override
  Future<void> clearSession() => _storage.clear();

  // login, me, restoreSession y saveSession: ver §13.
}
```

```dart
// Dentro de SessionController (§14)

/// "Cerrar sesión" en este dispositivo.
Future<void> logout() async {
  final s = current;
  if (s == null) return;                       // ya no hay sesión: nada que hacer
  await cerrarSesionLocal();                   // 1-2: estado, cancelaciones y almacenamiento
  unawaited(_repo.logout(s.accessToken));      // 3: best effort, resultado ignorado
}

/// "Cerrar sesión en todos los dispositivos". Lanza LogoutAllFailure si no hay confirmación.
Future<void> logoutAll() async {
  final s = current;
  if (s == null) return;
  _logoutAllEnCurso = true;
  try {
    final r = await _repo.logoutAll(s.accessToken);
    switch (r) {
      case CierreRemoto.confirmado:
        await cerrarSesionLocal(motivo: 'Se cerró la sesión en todos los dispositivos.');
      case CierreRemoto.tokenYaInvalido:
        await cerrarSesionLocal(motivo: kMsgSesionFinalizada);
      case CierreRemoto.sinConfirmar:
        throw const LogoutAllFailure(); // la sesión local se conserva; la UI ofrece reintentar
    }
  } finally {
    _logoutAllEnCurso = false;
  }
}
```

## 9. Revocación y desactivación (sesión que termina antes de expirar)

Un token puede dejar de servir **antes** de `expiresAtUtc` por:
- **logout-all** hecho desde otro dispositivo (o desde este, en otra pestaña o flujo);
- **usuario desactivado** por el administrador (por ejemplo, al desactivar la ficha de un estudiante con usuario vinculado, Fase 4 parte B);
- **revocación** del token concreto (logout).

El cliente **no recibe ninguna notificación push**: lo descubre en la siguiente petición protegida, que responde **401**. En ese momento:
1. Cierra la sesión local (estado, cancelaciones, almacenamiento, caché de datos).
2. Navega a `/login`.
3. Muestra **"Su sesión ha finalizado. Inicie sesión nuevamente."**.

Reglas:
- **No distinga el motivo** ni intente adivinarlo. No muestre "Su cuenta fue desactivada" ni "Se cerró desde otro dispositivo".
- No llame a `/logout` después de un 401: el token ya no sirve.
- Si el usuario fue desactivado, el siguiente intento de login responderá "Credenciales inválidas." (§3). Es el comportamiento esperado por privacidad.
- Si la app está abierta en una pantalla sin peticiones, el cierre ocurrirá en la próxima petición o, como muy tarde, al vencer el timer local. Si se quiere detectarlo antes, se puede llamar a `GET /api/auth/me` al volver del segundo plano (`resumed`). Es opcional y no debe hacerse en un bucle de sondeo.

## 10. Concurrencia en el cliente

Situaciones que deben quedar consistentes:

| Situación | Regla |
|---|---|
| Varias peticiones reciben 401 a la vez | **Un solo** cierre de sesión, una sola navegación y un solo mensaje. `cerrarSesionLocal` es *single-flight*: las llamadas concurrentes esperan el mismo `Future`; si ya no hay sesión, no hace nada |
| Logout mientras hay peticiones en curso | Se cancela el `CancelToken` de la sesión. Las respuestas canceladas no muestran errores ni escriben estado. Las que lleguen igualmente con 401 traen un token que ya no es el actual y se ignoran |
| Respuesta 401 tardía de una sesión anterior después de un login nuevo | El controlador compara el token usado con el actual. Si no coincide, **no** cierra la nueva sesión |
| Respuesta 200 tardía de una sesión anterior | Cancelada por el `CancelToken`. Además, los providers de datos dependen (`ref.watch`) del usuario de la sesión, así que se reconstruyen o se descartan al cambiar de sesión |
| Login mientras un cierre está en curso | `login()` espera a que termine el cierre antes de guardar la nueva sesión, para que el `clear()` del cierre no borre el token recién guardado |
| 401 durante un logout-all propio | Es consecuencia del propio logout-all (el sello ya rotó). Se cierra la sesión sin el mensaje de "sesión finalizada" |
| Expiración local y 401 al mismo tiempo | Gana el primero; el segundo no hace nada |
| Doble toque en "Cerrar sesión" | El segundo encuentra `current == null` y no hace nada |

Además:
- **Datos del usuario anterior:** al cerrar sesión, invalide los providers con datos del usuario (asignaturas, matrículas, perfil). La forma más simple es que dependan de `sessionControllerProvider` (o de un `currentUserIdProvider`) con `autoDispose`, de modo que el siguiente usuario nunca vea datos del anterior.
- **Formularios con cambios sin guardar** (por ejemplo, un Administrador editando una asignatura): si la escritura responde 401, los cambios **no** se guardaron. No los reenvíe después de volver a iniciar sesión sin que el usuario lo confirme.

## 11. Navegación por rol con go_router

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
5. Use `refreshListenable` (o un `ref.listen` sobre el estado de sesión) para que el router reaccione al login, al logout, al logout-all, a la expiración y a los 401.
6. La pantalla de login lee `SessionUnauthenticated.motivo` y lo muestra **una vez** (por ejemplo, en un banner o `SnackBar`).

> **El rol en la UI es solo de presentación.** Ocultar pantallas o botones mejora la experiencia, pero **no protege nada**. La seguridad real está en la API: cada endpoint valida el token, el estado del usuario y el rol, y responde 401 o 403. La app siempre debe manejar 403 aunque "no debería ocurrir".

## 12. Modelos (bocetos)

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
  final String accessToken; // opaco: incluye sst, que el cliente no usa
  final String tokenType;   // siempre "Bearer"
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

  /// Expiración efectiva: la menor entre la del servidor y la calculada con el reloj local (§7).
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

/// Contrato (Precisiones de la Fase 3): estudiante = {id, numeroCuenta, emailInstitucional}.
class EstudiantePerfil {
  const EstudiantePerfil({required this.id, required this.numeroCuenta, required this.emailInstitucional});
  final int id;
  final String numeroCuenta;
  final String emailInstitucional;
  factory EstudiantePerfil.fromJson(Map<String, dynamic> j) => EstudiantePerfil(
        id: j['id'] as int,
        numeroCuenta: j['numeroCuenta'] as String,
        emailInstitucional: j['emailInstitucional'] as String,
      );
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
  final bool activo;                  // con la Fase 4, un usuario inactivo recibe 401 y nunca llega aquí
  final DateTime? ultimoAccesoUtc;    // puede ser null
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

## 13. Repositorio (interfaz)

```dart
abstract interface class AuthRepository {
  /// 200 → LoginResponse. Lanza InvalidCredentialsFailure (401), ValidationFailure (400),
  /// TooManyRequestsFailure (429, con retryAfter), NetworkFailure o ServerFailure.
  Future<LoginResponse> login(LoginRequest request);

  /// GET /api/auth/me. 401 → SessionEndedFailure (el interceptor ya cerró la sesión).
  /// 5xx / red → ServerFailure / NetworkFailure, que NO cierran la sesión.
  Future<PerfilResponse> me();

  /// POST /api/auth/logout con el token indicado. No lanza: devuelve el resultado (§8.4).
  Future<CierreRemoto> logout(String accessToken);

  /// POST /api/auth/logout-all con el token indicado. No lanza: devuelve el resultado (§8.4).
  Future<CierreRemoto> logoutAll(String accessToken);

  /// Sesión guardada en flutter_secure_storage (o null).
  Future<StoredSession?> restoreSession();

  Future<void> saveSession(StoredSession session);

  /// Borra el almacenamiento local de la sesión. Idempotente.
  Future<void> clearSession();
}
```

## 14. Estado de sesión con Riverpod (boceto)

```dart
sealed class SessionState { const SessionState(); }
class SessionLoading extends SessionState { const SessionLoading(); }
class SessionUnauthenticated extends SessionState {
  const SessionUnauthenticated({this.motivo});
  final String? motivo; // kMsgSesionFinalizada, kMsgSesionExpirada, etc.
}
class SessionAuthenticated extends SessionState {
  const SessionAuthenticated(this.session);
  final StoredSession session;
}

class SessionController extends Notifier<SessionState> {
  static const margen = Duration(seconds: 60);

  Timer? _timer;
  Future<void>? _cierreEnCurso;      // single-flight del cierre local
  CancelToken _cancel = CancelToken(); // peticiones de la sesión actual
  bool _logoutAllEnCurso = false;

  AuthRepository get _repo => ref.read(authRepositoryProvider);

  @override
  SessionState build() {
    ref.onDispose(() => _timer?.cancel());
    Future.microtask(_restore);
    return const SessionLoading();
  }

  StoredSession? get current =>
      switch (state) { SessionAuthenticated(:final session) => session, _ => null };

  CancelToken get cancelToken => _cancel;

  Future<void> _restore() async {
    final s = await _repo.restoreSession();
    if (s == null || s.isExpired(margin: margen)) {
      await _repo.clearSession();
      state = const SessionUnauthenticated();
      return;
    }
    _activar(s);
    // Confirmación opcional con GET /api/auth/me: un 401 cierra la sesión a través del interceptor;
    // un 5xx o un error de red NO la cierran (la pantalla muestra "Reintentar").
  }

  Future<void> login(String email, String password) async {
    await _cierreEnCurso; // no mezclar con un cierre que aún está borrando el almacenamiento
    final recibido = DateTime.now().toUtc();
    final r = await _repo.login(LoginRequest(email: email, password: password)); // errores → formulario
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
        () => cerrarSesionLocal(motivo: kMsgSesionExpirada));
    state = SessionAuthenticated(s);
  }

  /// Cierre local idempotente y single-flight. No llama al servidor.
  Future<void> cerrarSesionLocal({String? motivo}) {
    if (_cierreEnCurso != null) return _cierreEnCurso!;
    if (state is SessionUnauthenticated) return Future.value(); // ya cerrada
    return _cierreEnCurso = _cerrar(motivo).whenComplete(() => _cierreEnCurso = null);
  }

  Future<void> _cerrar(String? motivo) async {
    _timer?.cancel();
    _cancel.cancel('sesion-cerrada'); // las peticiones en curso terminan como canceladas
    _cancel = CancelToken();
    state = SessionUnauthenticated(motivo: motivo); // primero el estado: el router navega ya
    await _repo.clearSession();
  }

  /// Lo llama el interceptor ante un 401 en una ruta protegida.
  Future<void> onUnauthorized(String tokenUsado) async {
    if (current?.accessToken != tokenUsado) return; // respuesta tardía de otra sesión: se ignora
    await cerrarSesionLocal(motivo: _logoutAllEnCurso ? null : kMsgSesionFinalizada);
  }

  // logout() y logoutAll(): ver §8.4.

  /// Llamar desde un WidgetsBindingObserver en AppLifecycleState.resumed.
  void verificarExpiracion() {
    final s = current;
    if (s != null && s.isExpired(margin: margen)) {
      cerrarSesionLocal(motivo: kMsgSesionExpirada);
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
  SessionController ctrl() => ref.read(sessionControllerProvider.notifier);
  dio.interceptors.add(AuthInterceptor(
    readSession: () => ctrl().current,
    sessionCancelToken: () => ctrl().cancelToken,
    onUnauthorized: (token) => ctrl().onUnauthorized(token),
    onLocalExpiry: () => ctrl().cerrarSesionLocal(motivo: kMsgSesionExpirada),
  ));
  return dio;
});

// Los providers de datos dependen de la sesión, para descartarse al cerrarla (§10).
final currentUserIdProvider = Provider<int?>((ref) {
  final s = ref.watch(sessionControllerProvider);
  return s is SessionAuthenticated ? s.session.user.id : null;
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

## 15. Tratamiento de errores por endpoint y contexto (tabla final)

### 15.1 Qué hace la app según el endpoint y el código

"Cierra la sesión" significa siempre: estado `SessionUnauthenticated`, almacenamiento borrado, peticiones canceladas, datos descartados y navegación a `/login`.

| Endpoint / contexto | 401 | 403 | 429 | 5xx | Red / timeout |
|---|---|---|---|---|---|
| `POST /api/auth/login` | "Credenciales inválidas." Limpia la contraseña. **No** hay sesión que cerrar | No previsto (anónimo). Error genérico | "Demasiados intentos. Intente más tarde." Botón deshabilitado `Retry-After` s | Error del servidor; el formulario se conserva | Error de conexión; el formulario se conserva |
| `GET /api/auth/me` al arrancar o al volver del segundo plano | Cierra la sesión con `kMsgSesionFinalizada` | No previsto (cualquier rol). Mantiene la sesión | Mantiene la sesión; reintento manual | **Mantiene la sesión**; "Reintentar" | **Mantiene la sesión**; "Reintentar" o modo sin conexión |
| `POST /api/auth/logout` | Cierra la sesión local (ya estaba cerrada antes de llamar) | Igual: sesión local ya cerrada | Igual | Igual | Igual. **Siempre** termina sin sesión local |
| `POST /api/auth/logout-all` | Cierra la sesión con `kMsgSesionFinalizada` | No previsto. Mantiene la sesión y muestra error | Mantiene la sesión; "No se pudo cerrar la sesión en todos los dispositivos. Intente de nuevo." | **Mantiene la sesión**; mismo mensaje y reintento | **Mantiene la sesión**; mismo mensaje y reintento |
| Cualquier GET protegido (listas, detalle) | Cierra la sesión con `kMsgSesionFinalizada` | Mantiene la sesión. "No tiene permisos para realizar esta acción." | Mantiene la sesión. Un reintento automático si `Retry-After` ≤ 5 s; si no, manual | **Mantiene la sesión**. Error y "Reintentar" | **Mantiene la sesión**. Error y "Reintentar" |
| Escrituras protegidas (POST/PUT/PATCH/DELETE de Administrador) | Cierra la sesión con `kMsgSesionFinalizada`. Los cambios **no** se guardaron y no se reenvían solos | Mantiene la sesión. Mensaje de permisos | Mantiene la sesión. **Sin** reintento automático | **Mantiene la sesión**. Error; el formulario se conserva para reintentar | **Mantiene la sesión**. Sin reintento automático (la escritura pudo aplicarse): al reintentar, refresque los datos antes |
| Petición cancelada por un cierre de sesión | — | — | — | — | Sin mensaje (silenciosa) |

Regla de oro: **solo un 401 fuera del login, o la expiración local, cierran la sesión sin que el usuario lo pida.** Un **500** (u otro 5xx) **nunca** borra la sesión: puede ser un fallo temporal del servidor o de la base de datos. Se muestra un error y se permite reintentar.

### 15.2 Mensajes al usuario

| Estado | Contexto | Mensaje al usuario (español) | Acción |
|---|---|---|---|
| 400 con `errors` | Formularios | Mensaje por campo; si no se puede asociar a un campo: "Revise los datos ingresados." | Marca los campos |
| 400 sin `errors` | General | "La solicitud no es válida." | — |
| 401 | `/api/auth/login` | "Credenciales inválidas." | Limpia la contraseña |
| 401 | Cualquier otra ruta | "Su sesión ha finalizado. Inicie sesión nuevamente." | Cierra la sesión (§9) |
| — | Expiración local | "Su sesión expiró. Inicie sesión nuevamente." | Cierra la sesión (§7) |
| 403 | Cualquiera | "No tiene permisos para realizar esta acción." | Mantiene la sesión |
| 404 | Cualquiera | "No se encontró el recurso solicitado." | Mantiene la sesión |
| 409 / 422 | Escrituras (Fase 4 parte B) | El `detail` del servidor (el contrato lo define en español para explicar el motivo). Si falta: "No se pudo completar la operación." | Mantiene la sesión y el formulario |
| 429 | Login | "Demasiados intentos. Intente más tarde." y "Podrá intentarlo de nuevo en N s." | Deshabilita el botón N s |
| 429 | Otras | "Demasiadas solicitudes. Espere N s e intente de nuevo." | Mantiene la sesión |
| 500 / 503 / otros 5xx | Cualquiera | "Ocurrió un error en el servidor. Intente más tarde." | **Mantiene la sesión.** No muestra `detail` ni `traceId` (puede ofrecer "copiar código de soporte" con el `traceId`) |
| Timeout | Cualquiera | "El servidor tardó demasiado en responder. Intente de nuevo." | Mantiene la sesión |
| Sin conexión | Cualquiera | "No se pudo conectar con el servidor. Verifique su conexión e intente de nuevo." | Mantiene la sesión |
| Respuesta no JSON o malformada | Cualquiera | "Ocurrió un error inesperado." | Registra solo el código y la ruta |

```dart
// Boceto
sealed class ApiFailure { const ApiFailure(this.mensaje); final String mensaje; }
class ValidationFailure extends ApiFailure {
  const ValidationFailure(super.mensaje, this.campos);
  final Map<String, List<String>> campos; // claves normalizadas a minúsculas
}
class InvalidCredentialsFailure extends ApiFailure { const InvalidCredentialsFailure() : super('Credenciales inválidas.'); }
class SessionEndedFailure extends ApiFailure { const SessionEndedFailure() : super(kMsgSesionFinalizada); }   // 401 del servidor
class SessionExpiredFailure extends ApiFailure { const SessionExpiredFailure() : super(kMsgSesionExpirada); } // expiración local
class ForbiddenFailure extends ApiFailure { const ForbiddenFailure() : super('No tiene permisos para realizar esta acción.'); }
class NotFoundFailure extends ApiFailure { const NotFoundFailure() : super('No se encontró el recurso solicitado.'); }
class BusinessRuleFailure extends ApiFailure { const BusinessRuleFailure(super.mensaje); } // 409 / 422 con detail
class TooManyRequestsFailure extends ApiFailure {
  const TooManyRequestsFailure(super.mensaje, this.retryAfter);
  final Duration? retryAfter;
}
class LogoutAllFailure extends ApiFailure {
  const LogoutAllFailure() : super('No se pudo cerrar la sesión en todos los dispositivos. Intente de nuevo.');
}
class NetworkFailure extends ApiFailure { const NetworkFailure(super.mensaje); }
class ServerFailure extends ApiFailure { const ServerFailure() : super('Ocurrió un error en el servidor. Intente más tarde.'); }
```

## 16. Checklist de pruebas

### flutter-dev (pruebas unitarias o de widgets, sin red real)

Login y modelos
- [ ] `LoginResponse.fromJson` y `PerfilResponse.fromJson` parsean los ejemplos del contrato. Las fechas quedan con `isUtc == true`. `ultimoAccesoUtc: null` no falla.
- [ ] `EstudiantePerfil.fromJson` lee `id`, `numeroCuenta` y `emailInstitucional`.
- [ ] `Rol.fromApi` acepta solo `Administrador`, `Docente` y `Estudiante` exactos. `docente` (minúsculas) o un valor desconocido devuelve `null`.
- [ ] `toString()` de `LoginRequest`, `LoginResponse` y `StoredSession` no contiene la contraseña ni el token.
- [ ] El interceptor agrega `Authorization: Bearer …` a las rutas protegidas y **no** al login.
- [ ] Un 401 en el login **no** dispara un cierre de sesión y muestra "Credenciales inválidas.".
- [ ] Un 429 con `Retry-After: 30` deshabilita el botón unos 30 s y muestra la cuenta regresiva. Sin la cabecera, solo el mensaje genérico.
- [ ] `parseRetryAfter` acepta segundos y una fecha HTTP, e ignora valores inválidos.
- [ ] Timeout, sin conexión y 5xx en el login muestran su mensaje y conservan el email.

Expiración
- [ ] Una sesión guardada y vencida (con margen) se borra al arrancar y la app va a `/login`.
- [ ] El timer de expiración cierra la sesión en `expiraEfectiva - 60 s` (con `fakeAsync`) y muestra "Su sesión expiró. Inicie sesión nuevamente.". **No** llama a `/logout`.
- [ ] La expiración efectiva usa el mínimo entre `expiresAtUtc` y `recibido + expiresInSeconds` (simular un reloj desfasado).
- [ ] `verificarExpiracion()` al volver del segundo plano cierra una sesión vencida.

Logout
- [ ] `logout()` con 204: almacenamiento borrado, estado `SessionUnauthenticated` sin motivo, router en `/login`. La petición lleva `Authorization` con el token capturado.
- [ ] `logout()` con 401, 500, timeout y sin conexión: **en todos** el almacenamiento queda borrado y la app en `/login`.
- [ ] `logout()` no espera a la red: el estado cambia antes de que responda el servidor (adaptador que tarda 5 s).
- [ ] El 401 de `/logout` **no** pasa por `onUnauthorized` (no hay doble cierre ni mensaje de "sesión finalizada").
- [ ] Doble toque en "Cerrar sesión": una sola llamada al servidor.

Logout-all
- [ ] 204: sesión local cerrada y mensaje "Se cerró la sesión en todos los dispositivos.".
- [ ] 401: sesión local cerrada con "Su sesión ha finalizado. Inicie sesión nuevamente.".
- [ ] 500, timeout y sin conexión: la sesión local **se conserva**, se muestra "No se pudo cerrar la sesión en todos los dispositivos. Intente de nuevo." y el reintento funciona.
- [ ] Un 401 de otra petición que llega mientras logout-all está en curso cierra la sesión una sola vez y sin el mensaje de "sesión finalizada".

Revocación, desactivación y 5xx
- [ ] Un 401 en cualquier GET o escritura protegida borra el almacenamiento, deja `SessionUnauthenticated(motivo: kMsgSesionFinalizada)` y el router lleva a `/login`.
- [ ] El mensaje es idéntico sea cual sea el `WWW-Authenticate` o el `detail` del 401.
- [ ] Un 500 y un 503 en un endpoint protegido **no** borran la sesión: se muestra el error y "Reintentar" vuelve a llamar.
- [ ] Un 500 en `GET /api/auth/me` al arrancar **no** borra la sesión.
- [ ] Un 403 mantiene la sesión y muestra "No tiene permisos para realizar esta acción.".
- [ ] Un 409/422 en una escritura muestra el `detail` y conserva el formulario.

Concurrencia
- [ ] Tres 401 simultáneos producen un solo `clearSession`, una sola navegación y un solo mensaje.
- [ ] Un logout con peticiones en curso las cancela; las canceladas no muestran errores.
- [ ] Un 401 tardío con el token de una sesión anterior **no** cierra la sesión nueva (login A → logout → login B → llega el 401 de A).
- [ ] Un login iniciado mientras termina un cierre no queda borrado por el `clear()` del cierre.
- [ ] Tras cerrar la sesión de un Docente e iniciar como Administrador, no se ven datos cacheados del Docente.

Navegación y almacenamiento
- [ ] Redirecciones: un Docente que entra en `/admin` va a `/docente`. Sin sesión, `/docente` va a `/login`. Con sesión, `/login` va a la ruta de inicio de su rol.
- [ ] Todo cierre de sesión borra todas las claves de `flutter_secure_storage` (mock del storage).
- [ ] No hay usos de `SharedPreferences` para el token (revisión de código o búsqueda con grep).

### qa-tester (además de lo anterior)
- [ ] Revisar que ningún log (`print`, `debugPrint`, `LogInterceptor`) contenga `Authorization`, `accessToken` ni `password`.
- [ ] Verificar que el `network_security_config` existe **solo** en `src/debug` y que el manifiesto `main` no tiene `usesCleartextTraffic="true"`.
- [ ] Verificar que la URL base se toma de `--dart-define` y no está escrita a mano en los servicios.
- [ ] Los mensajes del 401 y del 429 en el login son idénticos para un correo existente, uno inexistente, un usuario inactivo y una cuenta bloqueada.
- [ ] La UI no muestra mensajes distintos según el motivo del 401 de sesión (expirado, revocado, logout-all, desactivado).
- [ ] La UI muestra el distintivo "Datos simulados" donde haya datos de los simuladores de Canvas o Zoom, y ningún texto afirma una integración real.
- [ ] Prueba manual en el emulador **solo** con un AVD exclusivo de AulaCheck autorizado por el usuario:
  - [ ] login de cada rol, navegación y acceso cruzado (403);
  - [ ] bloqueo después de 5 intentos fallidos (401 en el 5.º, 429 después);
  - [ ] expiración, con `Jwt:ExpirationMinutes` reducido en el entorno local;
  - [ ] **logout**: después de cerrar sesión, el token anterior (capturado en una prueba de API, no desde la app) responde 401;
  - [ ] **logout-all**: con dos sesiones del mismo usuario (por ejemplo, la app y una petición por Swagger o `curl` a `localhost:5250`), logout-all en una deja la otra en 401, y la app vuelve al login con "Su sesión ha finalizado. Inicie sesión nuevamente." en su siguiente petición;
  - [ ] **revocación desde otro dispositivo**: logout-all hecho desde Swagger con el mismo usuario; la app, en su siguiente petición o al volver del segundo plano, va al login con el mensaje de sesión finalizada;
  - [ ] **usuario desactivado**: un Administrador desactiva al estudiante vinculado (Fase 4 parte B) mientras la app tiene la sesión de ese estudiante abierta; la siguiente petición lleva al login, y el nuevo intento de login responde "Credenciales inválidas.";
  - [ ] **error de red sin cierre** (los 5xx se cubren en las pruebas unitarias con un adaptador falso): con la API detenida (solo el proceso de AulaCheck iniciado para la prueba) la app muestra el error de conexión y conserva la sesión; al volver a arrancar la API, "Reintentar" funciona sin pedir login.
