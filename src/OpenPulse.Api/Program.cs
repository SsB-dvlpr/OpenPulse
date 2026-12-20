using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenPulse.Api.Configuration;
using OpenPulse.Api.Endpoints;
using OpenPulse.Api.Middleware;
using OpenPulse.Api.OpenApi;
using OpenPulse.Api.Services;
using OpenPulse.Application;
using OpenPulse.Application.Common.Interfaces;
using OpenPulse.Infrastructure;
using OpenPulse.Infrastructure.Authentication;
using OpenPulse.Infrastructure.Configuration;

DotEnvLoader.LoadIfPresent();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Fail-fast at API startup if JWT signing key is missing or weaker than 256 bits (32 bytes).
builder.Services
    .AddOptions<JwtOptions>()
    .Validate(
        jwt => !string.IsNullOrWhiteSpace(jwt.SigningKey) &&
               Encoding.UTF8.GetBytes(jwt.SigningKey).Length >= JwtOptions.MinimumSigningKeyBytes,
        $"Jwt:SigningKey (or JWT_SIGNING_KEY) must be configured and at least {JwtOptions.MinimumSigningKeyBytes} bytes long. Copy .env.example to .env and set a strong signing key.")
    .ValidateOnStart();

builder.Services
    .AddOptions<RateLimitingOptions>()
    .Configure<IConfiguration>((options, config) =>
    {
        config.GetSection(RateLimitingOptions.SectionName).Bind(options);
    });

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((jwtBearerOptions, jwtOptionsAccessor) =>
    {
        var jwt = jwtOptionsAccessor.Value;
        var keyBytes = Encoding.UTF8.GetBytes(jwt.SigningKey);
        if (keyBytes.Length < JwtOptions.MinimumSigningKeyBytes)
        {
            throw new InvalidOperationException(
                $"Jwt:SigningKey (or JWT_SIGNING_KEY) must be configured and at least {JwtOptions.MinimumSigningKeyBytes} bytes long. Copy .env.example to .env and set a strong signing key.");
        }

        jwtBearerOptions.MapInboundClaims = false;
        jwtBearerOptions.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.OnRejected = async (context, cancellationToken) =>
    {
        var rlOptions = context.HttpContext.RequestServices
            .GetRequiredService<IOptions<RateLimitingOptions>>().Value;

        var retryAfterSeconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            : Math.Max(1, rlOptions.AuthWindowSeconds);

        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.Headers.RetryAfter =
            retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        var traceId = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
        var problem = new ProblemDetails
        {
            Type = "https://openpulse.dev/errors/rate-limit-exceeded",
            Title = "Too many requests.",
            Status = StatusCodes.Status429TooManyRequests,
            Detail = $"Rate limit exceeded. Please retry after {retryAfterSeconds} seconds.",
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = traceId;
        problem.Extensions["retryAfterSeconds"] = retryAfterSeconds;

        await context.HttpContext.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: "application/problem+json; charset=utf-8",
            cancellationToken: cancellationToken);
    };

    options.AddPolicy(RateLimitingOptions.AuthStrictPolicy, httpContext =>
    {
        var rlOptions = httpContext.RequestServices
            .GetRequiredService<IOptions<RateLimitingOptions>>().Value;

        if (!rlOptions.Enabled)
        {
            return RateLimitPartition.GetNoLimiter("disabled");
        }

        var partitionKey = ResolveClientIpPartitionKey(httpContext);
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, rlOptions.AuthPermitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, rlOptions.AuthWindowSeconds)),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.AddPolicy(RateLimitingOptions.ApiGeneralPolicy, httpContext =>
    {
        var rlOptions = httpContext.RequestServices
            .GetRequiredService<IOptions<RateLimitingOptions>>().Value;

        if (!rlOptions.Enabled)
        {
            return RateLimitPartition.GetNoLimiter("disabled");
        }

        var userSubject = httpContext.User.FindFirstValue("sub")
            ?? httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var partitionKey = !string.IsNullOrWhiteSpace(userSubject)
            ? $"user:{userSubject}"
            : $"ip:{ResolveClientIpPartitionKey(httpContext)}";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, rlOptions.ApiPermitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, rlOptions.ApiWindowSeconds)),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
});

var allowedOrigins = ResolveAllowedOrigins(builder.Configuration);
ValidateCorsOrigins(allowedOrigins);

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseMiddleware<SecurityHeadersMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "OpenPulse V2 API");
        options.RoutePrefix = "swagger";
    });
}

app.UseCors("FrontendPolicy");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapAuthEndpoints();
app.MapMonitorEndpoints();
app.MapIncidentEndpoints();
app.MapDashboardEndpoints();

// Full health endpoint: verifies both API liveness and live PostgreSQL connectivity.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = WriteHealthJsonResponse,
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status200OK,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
    }
});

// Liveness-only probe: confirms the API host process is responsive without checking external dependencies.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("live"),
    ResponseWriter = WriteHealthJsonResponse,
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status200OK,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
    }
});

app.Run();

static string ResolveClientIpPartitionKey(HttpContext httpContext)
{
    return httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

static string[] ResolveAllowedOrigins(IConfiguration configuration)
{
    var envOrigins = configuration["CORS_ALLOWED_ORIGINS"];
    if (!string.IsNullOrWhiteSpace(envOrigins))
    {
        return envOrigins
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    var sectionOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
    return sectionOrigins is { Length: > 0 }
        ? sectionOrigins
        : ["http://localhost:5173"];
}

static void ValidateCorsOrigins(string[] allowedOrigins)
{
    foreach (var origin in allowedOrigins)
    {
        if (string.Equals(origin.Trim(), "*", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Wildcard CORS origin '*' cannot be combined with AllowCredentials(). Configure explicit allowed origins via Cors:AllowedOrigins or CORS_ALLOWED_ORIGINS.");
        }
    }
}

static Task WriteHealthJsonResponse(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json; charset=utf-8";

    var payload = new
    {
        status = report.Status.ToString(),
        service = "OpenPulse.Api",
        timestampUtc = DateTimeOffset.UtcNow,
        totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 2),
            description = entry.Value.Description
        })
    };

    var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    });

    return context.Response.WriteAsync(json);
}

public partial class Program;
