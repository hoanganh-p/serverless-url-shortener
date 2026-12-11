using Amazon.Lambda.AspNetCoreServer;

namespace UrlShortener.Api;

/// <summary>
/// Lambda entry point for container image deployment.
/// Uses APIGatewayHttpApiV2ProxyFunction for HTTP API (payload v2).
/// </summary>
public class LambdaEntryPoint : APIGatewayHttpApiV2ProxyFunction
{
    protected override void Init(IWebHostBuilder builder)
    {
        builder.UseStartup<LambdaStartup>();
    }
}

/// <summary>
/// Startup class for Lambda container image compatibility.
/// Actual configuration lives in Program.cs top-level statements.
/// </summary>
public class LambdaStartup
{
    public void ConfigureServices(IServiceCollection services)
    {
        // Services configured in Program.cs
    }

    public void Configure(IApplicationBuilder app)
    {
        // Pipeline configured in Program.cs
    }
}