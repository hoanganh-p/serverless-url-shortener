using Amazon.Lambda.AspNetCoreServer;
using Microsoft.AspNetCore.HttpOverrides;
using UrlShortener.Api.Endpoints;
using UrlShortener.Api.Extensions;
using UrlShortener.Api.Middleware;
using UrlShortener.Api.Shared.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddSharedInfrastructureServices(builder.Configuration)
    .AddLambdaHosting()
    .AddJwtAuthentication(builder.Configuration)
    .AddCorsPolicy(builder.Configuration)
    .AddRateLimitingPolicies()
    .AddForwardedHeaders()
    .AddFunctionRouting(builder.Configuration);

var app = builder.Build();

app.UseGlobalExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseForwardedHeaders();
app.UseCors("AllowCors");
app.UseRateLimiter();

var functionGroup = builder.Configuration["FUNCTION_GROUP"] ?? "all";
var requiresAuthentication = functionGroup is "all" or "auth" or "url-management";
if (requiresAuthentication)
{
    app.UseAuthentication();
    app.UseAuthorization();
}

app.MapAuthEndpoints();
app.MapUrlEndpoints();
app.MapRedirectEndpoints();

if (functionGroup != "redirect")
{
    app.MapHealthChecks("/health");
    app.MapGet("/", () => "URL Shortener API Running");
}

app.Run();

public partial class Program { }