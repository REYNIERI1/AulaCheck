using System.Globalization;
using System.Threading.RateLimiting;
using AulaCheck.Application.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AulaCheck.Api.Security;

/// <summary>Autenticación JWT, autorización por roles y límite de intentos de inicio de sesión.</summary>
internal static class SecurityServiceCollectionExtensions
{
    /// <summary>Nombre de la política de rate limiting de <c>POST /api/auth/login</c>.</summary>
    public const string LoginRateLimitPolicy = "login";

    /// <summary>Partición usada cuando no se conoce la IP remota.</summary>
    public const string ParticionDesconocida = "desconocido";

    /// <summary>Nombre del claim de rol (corto, sin mapeo a los URIs de WS-Federation).</summary>
    public const string RoleClaimType = "role";

    /// <summary>Nombre del claim de nombre para mostrar.</summary>
    public const string NameClaimType = "name";

    /// <summary>
    /// Enlaza y valida al arrancar <see cref="JwtOptions"/> y <see cref="AuthOptions"/>; configura JwtBearer,
    /// la autorización (con política de reserva) y el limitador de peticiones.
    /// </summary>
    public static IServiceCollection AddAulaCheckSecurity(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        // Opciones validadas al arrancar: sin clave válida la API no inicia (el mensaje nunca incluye la clave).
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName)).ValidateOnStart();
        services.AddOptions<AuthOptions>().Bind(configuration.GetSection(AuthOptions.SectionName)).ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) => ConfigurarJwtBearer(bearer, jwtOptions.Value, environment));

        services.AddAuthorizationBuilder()
            // Reserva: toda acción de controlador sin [Authorize] ni [AllowAnonymous] exige un usuario autenticado.
            // No se aplica a peticiones sin endpoint (404) ni a los endpoints de rechazo que crea el enrutamiento
            // (405 método no permitido, 415 tipo de contenido no soportado), que no son acciones de controlador.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAssertion(context =>
                    context.User.Identity?.IsAuthenticated == true
                    || !EsAccionDeControlador(context.Resource))
                .Build());

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LoginRateLimitPolicy, httpContext =>
            {
                var limites = httpContext.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value.RateLimit;
                var particion = httpContext.Connection.RemoteIpAddress?.ToString() ?? ParticionDesconocida;
                return RateLimitPartition.GetFixedWindowLimiter(particion, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limites.PermitLimit,
                    Window = TimeSpan.FromSeconds(limites.WindowSeconds),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
            });
            options.OnRejected = async (context, _) =>
            {
                var segundos = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? (int)Math.Ceiling(retryAfter.TotalSeconds)
                    : context.HttpContext.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value.RateLimit.WindowSeconds;
                context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, segundos).ToString(CultureInfo.InvariantCulture);
                await ProblemResponses.WriteAsync(
                    context.HttpContext,
                    StatusCodes.Status429TooManyRequests,
                    "Demasiadas solicitudes",
                    ProblemResponses.MensajeDemasiadosIntentos);
            };
        });

        return services;
    }

    /// <summary>
    /// Indica si el recurso de autorización corresponde a una acción de controlador real. Si el recurso no es
    /// un <see cref="HttpContext"/> conocido, se trata como acción (se exige autenticación: opción segura).
    /// </summary>
    private static bool EsAccionDeControlador(object? resource)
        => resource switch
        {
            HttpContext httpContext => httpContext.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is not null,
            _ => true,
        };

    private static void ConfigurarJwtBearer(JwtBearerOptions bearer, JwtOptions jwt, IHostEnvironment environment)
    {
        bearer.RequireHttpsMetadata = !environment.IsDevelopment();
        bearer.MapInboundClaims = false; // conserva los nombres cortos: sub, email, name, role...
        bearer.SaveToken = false;
        bearer.IncludeErrorDetails = false; // sin error_description en WWW-Authenticate

        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(JwtOptions.DecodificarClave(jwt.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(jwt.ClockSkewSeconds),
            NameClaimType = NameClaimType,
            RoleClaimType = RoleClaimType,
        };

        bearer.Events = new JwtBearerEvents
        {
            // Fase 4: usuario existente y activo, sello de seguridad vigente y jti no revocado (consulta a la base).
            OnTokenValidated = ValidacionSesion.OnTokenValidatedAsync,
            OnChallenge = async context =>
            {
                // Se sustituye la respuesta por defecto: 401 + "WWW-Authenticate: Bearer" + ProblemDetails,
                // sin el detalle de la excepción de validación del token.
                context.HandleResponse();
                if (context.Response.HasStarted)
                {
                    return;
                }

                context.Response.Headers.WWWAuthenticate = JwtBearerDefaults.AuthenticationScheme;
                await ProblemResponses.WriteAsync(
                    context.HttpContext,
                    StatusCodes.Status401Unauthorized,
                    "No autenticado",
                    ProblemResponses.MensajeNoAutenticado);
            },
            OnForbidden = async context =>
            {
                if (context.Response.HasStarted)
                {
                    return;
                }

                await ProblemResponses.WriteAsync(
                    context.HttpContext,
                    StatusCodes.Status403Forbidden,
                    "Acceso denegado",
                    ProblemResponses.MensajeProhibido);
            },
        };
    }
}
