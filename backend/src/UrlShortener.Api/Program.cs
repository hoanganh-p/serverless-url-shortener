using Amazon.Lambda.AspNetCoreServer.Hosting;
using Amazon.Lambda.AspNetCoreServer;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using UrlShortener.Application;
using UrlShortener.Application.Options;
using UrlShortener.Application.Services.Interfaces;
using UrlShortener.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Load JWT secret from AWS Secrets Manager in production
var jwtSecretArn = builder.Configuration["JWT_SECRET_ARN"];
var jwtSecret = builder.Configuration["JwtSettings__Secret"];

if (!string.IsNullOrEmpty(jwtSecretArn) && string.IsNullOrEmpty(jwtSecret))
{
    try
    {
        using var secretsClient = new AmazonSecretsManagerClient();
        var response = await secretsClient.GetSecretValueAsync(new GetSecretValueRequest
        {
            SecretId = jwtSecretArn
        });

        if (!string.IsNullOrEmpty(response.SecretString))
        {
            var secretJson = JsonSerializer.Deserialize<JsonElement>(response.SecretString);
            if (secretJson.TryGetProperty("SecretKey", out var secretKey))
            {
                jwtSecret = secretKey.GetString();
                builder.Configuration["JwtSettings__Secret"] = jwtSecret;
            }
            if (secretJson.TryGetProperty("Issuer", out var issuer))
            {
                builder.Configuration["JwtSettings__Issuer"] = issuer.GetString();
            }
            if (secretJson.TryGetProperty("Audience", out var audience))
            {
                builder.Configuration["JwtSettings__Audience"] = audience.GetString();
            }
            if (secretJson.TryGetProperty("ExpirationInMinutes", out var exp))
            {
                builder.Configuration["JwtSettings__ExpirationInMinutes"] = exp.GetString();
            }
        }
    }
    catch (Exception ex)
    {
        var logger = builder.Services.BuildServiceProvider().GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Failed to retrieve JWT secret from Secrets Manager");
    }
}

builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>();
if (jwtOptions is null)
{
    throw new InvalidOperationException("JwtOptions configuration section is missing.");
}

if (string.IsNullOrWhiteSpace(jwtOptions.Secret))
{
    throw new InvalidOperationException("JwtOptions.Secret is missing. Set JwtSettings__Secret or JWT_SECRET_ARN.");
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Add AWS Lambda hosting (works for both Lambda and local)
builder.Services.AddAWSLambdaHosting(LambdaEventSource.HttpApi);

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.SaveToken = true;
        options.RequireHttpsMetadata = false; // API Gateway handles TLS termination
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Secret)),
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "AllowCors",
        policy =>
        {
            var allowedOrigins = builder.Configuration["AllowedOrigins"] ?? "*";
            if (allowedOrigins == "*")
            {
                policy.AllowAnyOrigin()
                    .AllowAnyHeader()
                    .AllowAnyMethod();
            }
            else
            {
                policy.WithOrigins(allowedOrigins.Split(','))
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            }
        });
});

builder.Services.AddAuthorization();
builder.Services.AddControllers();
builder.Services.AddHealthChecks();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Partition by client IP from X-Forwarded-For (set by API Gateway/ALB)
    // Falls back to RemoteIpAddress for local dev
    Func<HttpContext, string> getClientIp = context =>
        context.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
        ?? context.Connection.RemoteIpAddress?.ToString()
        ?? "unknown";

    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            getClientIp(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("url-create", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            getClientIp(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddFixedWindowLimiter("fixed", policy =>
    {
        policy.PermitLimit = 100;
        policy.Window = TimeSpan.FromMinutes(1);
        policy.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        policy.QueueLimit = 2;
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Add custom metrics for CloudWatch
builder.Services.AddSingleton<UrlShortenerMetrics>();

var app = builder.Build();

// Global exception handler
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exceptionHandlerPathFeature = context.Features.Get<IExceptionHandlerPathFeature>();
        var exception = exceptionHandlerPathFeature?.Error;

        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
        logger.LogError(exception, "Unhandled exception");

        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new { message = "An unexpected error occurred." });
    });
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseForwardedHeaders();
app.UseCors("AllowCors");
// Don't use HTTPS redirection in Lambda (API Gateway handles TLS)
// app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.MapGet("/", () => "URL Shortener API Running");

app.Run();

public partial class Program
{
}

// Lambda entry point for container image
public class LambdaEntryPoint : APIGatewayHttpApiV2ProxyFunction
{
    protected override void Init(IWebHostBuilder builder)
    {
        builder.UseStartup<Startup>();
    }
}

// Startup class for Lambda
public class Startup
{
    public void ConfigureServices(IServiceCollection services)
    {
        // Services are configured in Program.cs via top-level statements
        // This class exists for LambdaEntryPoint compatibility
    }

    public void Configure(IApplicationBuilder app)
    {
        // Pipeline is configured in Program.cs
    }
}

// Custom CloudWatch metrics using Embedded Metric Format (EMF)
// CloudWatch automatically extracts metrics from structured logs
public class UrlShortenerMetrics
{
    private readonly ILogger<UrlShortenerMetrics> _logger;
    private readonly string _environment;

    public UrlShortenerMetrics(ILogger<UrlShortenerMetrics> logger, IConfiguration configuration)
    {
        _logger = logger;
        _environment = configuration["ASPNETCORE_ENVIRONMENT"] ?? "Development";
    }

    private void EmitMetric(string metricName, int value = 1, string unit = "Count")
    {
        var emf = new
        {
            _aws = new
            {
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                CloudWatchMetrics = new[]
                {
                    new
                    {
                        Namespace = "UrlShortener",
                        Dimensions = new[] { new[] { "Environment" } },
                        Metrics = new[]
                        {
                            new { Name = metricName, Unit = unit }
                        }
                    }
                }
            },
            Environment = _environment,
            [metricName] = value
        };

        _logger.LogInformation(System.Text.Json.JsonSerializer.Serialize(emf));
    }

    public void RecordUrlCreated() => EmitMetric("UrlsCreated");
    public void RecordRedirect() => EmitMetric("Redirects");
    public void RecordCreationError() => EmitMetric("UrlCreationErrors");
}
