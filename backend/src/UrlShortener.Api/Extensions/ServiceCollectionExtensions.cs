using Amazon.Lambda.AspNetCoreServer;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using UrlShortener.Api.Features;
using UrlShortener.Api.Observability;
using UrlShortener.Api.Shared.Infrastructure;
using UrlShortener.Api.Features.Auth.Infrastructure;

namespace UrlShortener.Api.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds JWT authentication with secret loaded from AWS Secrets Manager.
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var functionGroup = configuration["FUNCTION_GROUP"] ?? "all";
        var requiresAuthentication = functionGroup is "all" or "auth" or "url-management";

        if (!requiresAuthentication)
        {
            return services;
        }

        // Load JWT secret from AWS Secrets Manager in production
        var jwtSecretArn = configuration["JWT_SECRET_ARN"];
        var jwtSecret = configuration["JwtSettings__Secret"];

        if (!string.IsNullOrEmpty(jwtSecretArn) && string.IsNullOrEmpty(jwtSecret))
        {
            try
            {
                using var secretsClient = new AmazonSecretsManagerClient();
                var response = secretsClient.GetSecretValueAsync(new GetSecretValueRequest
                {
                    SecretId = jwtSecretArn
                }).GetAwaiter().GetResult();

                if (!string.IsNullOrEmpty(response.SecretString))
                {
                    var secretJson = JsonSerializer.Deserialize<JsonElement>(response.SecretString);
                    if (secretJson.TryGetProperty("SecretKey", out var secretKey))
                    {
                        jwtSecret = secretKey.GetString()!;
                        configuration["JwtSettings__Secret"] = jwtSecret;
                    }
                    if (secretJson.TryGetProperty("Issuer", out var issuer))
                    {
                        configuration["JwtSettings__Issuer"] = issuer.GetString();
                    }
                    if (secretJson.TryGetProperty("Audience", out var audience))
                    {
                        configuration["JwtSettings__Audience"] = audience.GetString();
                    }
                    if (secretJson.TryGetProperty("ExpirationInMinutes", out var exp))
                    {
                        configuration["JwtSettings__ExpirationInMinutes"] = exp.GetString();
                    }
                }
            }
            catch (Exception ex)
            {
                // Log but don't throw - let validation handle missing secret
                var loggerFactory = services.BuildServiceProvider().GetRequiredService<ILoggerFactory>();
                var logger = loggerFactory.CreateLogger("JwtSecretLoader");
                logger.LogError(ex, "Failed to retrieve JWT secret from Secrets Manager");
            }
        }

        var jwtOptions = configuration.GetSection("JwtSettings").Get<JwtOptions>();
        if (jwtOptions is null)
        {
            throw new InvalidOperationException("JwtOptions configuration section is missing.");
        }

        if (string.IsNullOrWhiteSpace(jwtOptions.Secret))
        {
            throw new InvalidOperationException("JwtOptions.Secret is missing. Set JwtSettings__Secret or JWT_SECRET_ARN.");
        }

        services.AddAuthentication(options =>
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

        return services;
    }

    /// <summary>
    /// Adds CORS policy based on AllowedOrigins configuration.
    /// </summary>
    public static IServiceCollection AddCorsPolicy(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCors(options =>
        {
            options.AddPolicy("AllowCors", policy =>
            {
                var allowedOrigins = configuration["AllowedOrigins"] ?? "*";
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

        return services;
    }

    /// <summary>
    /// Adds rate limiting policies for different endpoint groups.
    /// </summary>
    public static IServiceCollection AddRateLimitingPolicies(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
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

        return services;
    }

    /// <summary>
    /// Adds controllers with function-group-based feature filtering.
    /// </summary>
    public static IServiceCollection AddFunctionRouting(this IServiceCollection services, IConfiguration configuration)
    {
        var functionGroup = configuration["FUNCTION_GROUP"] ?? "all";

        if (functionGroup is not ("all" or "auth" or "url-management" or "redirect"))
        {
            throw new InvalidOperationException($"Unsupported FUNCTION_GROUP '{functionGroup}'.");
        }

        services.AddControllers()
            .ConfigureApplicationPartManager(manager =>
                manager.FeatureProviders.Add(new FunctionControllerFeatureProvider(functionGroup)));

        services.AddHealthChecks();
        return services;
    }

    /// <summary>
    /// Adds AWS Lambda hosting support.
    /// </summary>
    public static IServiceCollection AddLambdaHosting(this IServiceCollection services)
    {
        services.AddAWSLambdaHosting(LambdaEventSource.HttpApi);
        return services;
    }

    /// <summary>
    /// Adds shared infrastructure (DynamoDB, repositories, security, metrics).
    /// </summary>
    public static IServiceCollection AddSharedInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSharedInfrastructure(configuration);
        services.AddSingleton<UrlShortenerMetrics>();
        return services;
    }

    /// <summary>
    /// Configures forwarded headers for API Gateway/ALB proxy.
    /// </summary>
    public static IServiceCollection AddForwardedHeaders(this IServiceCollection services)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedHost;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        return services;
    }
}