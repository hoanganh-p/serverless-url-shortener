using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UrlShortener.Api.Features.UrlManagement.Infrastructure;
using UrlShortener.Api.Features.Auth.Infrastructure;

namespace UrlShortener.IntegrationTests;

public sealed class TestApplicationFactory : WebApplicationFactory<Program>
{
    public InMemoryUrlRepository UrlRepository { get; } = new();
    public InMemoryUserRepository UserRepository { get; } = new();

    public TestApplicationFactory(string functionGroup = "all")
    {
        Environment.SetEnvironmentVariable("JWT_SECRET_ARN", string.Empty);
        Environment.SetEnvironmentVariable("JwtSettings__Secret", "test-only-signing-key-with-at-least-32-chars");
        Environment.SetEnvironmentVariable("JwtSettings__Issuer", "url-shortener-tests");
        Environment.SetEnvironmentVariable("JwtSettings__Audience", "url-shortener-test-client");
        Environment.SetEnvironmentVariable("JwtSettings__ExpirationInMinutes", "5");
        FunctionGroup = functionGroup;
    }

    private string FunctionGroup { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FUNCTION_GROUP"] = FunctionGroup
            });
        });
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IUrlRepository>();
            services.AddSingleton<IUrlRepository>(UrlRepository);
            services.RemoveAll<IUserRepository>();
            services.AddSingleton<IUserRepository>(UserRepository);
        });
    }
}