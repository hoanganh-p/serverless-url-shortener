using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using UrlShortener.Api.Features.UrlManagement.DTOs;
using UrlShortener.Api.Features.Auth.DTOs;

namespace UrlShortener.IntegrationTests;

public sealed class ApiIntegrationTests
{
    [Fact]
    public async Task HealthEndpoint_ReturnsOk()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AuthFunction_ExposesAuthRoutesButNotUrlRoutes()
    {
        using var factory = new TestApplicationFactory("auth");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var authResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = "missing-user", password = "wrong-password" });
        var urlResponse = await client.PostAsJsonAsync(
            "/api/urls/create",
            new CreateUrlRequest { OriginalUrl = "https://example.com" });

        Assert.Equal(HttpStatusCode.Unauthorized, authResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, urlResponse.StatusCode);
    }

    [Fact]
    public async Task UrlManagementFunction_DoesNotExposeAuthOrRedirectRoutes()
    {
        using var factory = new TestApplicationFactory("url-management");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var authResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = "missing-user", password = "wrong-password" });
        var redirectResponse = await client.GetAsync("/missing-code");

        Assert.Equal(HttpStatusCode.NotFound, authResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, redirectResponse.StatusCode);
    }

    [Fact]
    public async Task RedirectFunction_ExposesRedirectWithoutRequiringJwt()
    {
        using var factory = new TestApplicationFactory("redirect");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var redirectResponse = await client.GetAsync("/missing-code");
        var authResponse = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.NotFound, redirectResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, authResponse.StatusCode);
    }

    [Fact]
    public async Task CreateUrl_WithInvalidUrl_ReturnsBadRequest()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.PostAsJsonAsync(
            "/api/urls/create",
            new CreateUrlRequest { OriginalUrl = "not-a-url" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateUrl_ThenRedirect_ReturnsCreatedAndIncrementsClickCount()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        const string originalUrl = "https://example.com/path";

        var createResponse = await client.PostAsJsonAsync(
            "/api/urls/create",
            new CreateUrlRequest { OriginalUrl = originalUrl });
        var created = await createResponse.Content.ReadFromJsonAsync<CreateUrlResponse>();

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.NotNull(created);
        Assert.False(string.IsNullOrWhiteSpace(created.ShortCode));
        Assert.Equal($"/{created.ShortCode}", createResponse.Headers.Location?.AbsolutePath);

        var redirectResponse = await client.GetAsync($"/{created.ShortCode}");

        Assert.Equal(HttpStatusCode.Found, redirectResponse.StatusCode);
        Assert.Equal(new Uri(originalUrl), redirectResponse.Headers.Location);
        Assert.Equal(1, factory.UrlRepository.ClickCountFor(created.ShortCode));
    }

    [Fact]
    public async Task MissingShortCode_ReturnsNotFound()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/missing-code");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UserUrls_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/api/urls/user/all");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RegisterAndLogin_ProvidesTokenForAuthorizedEndpoint()
    {
        using var factory = new TestApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest { Username = "integration-user", Password = "test-password", Email = "integration@example.com" });
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Username = "integration-user", Password = "test-password" });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        using var loginJson = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
        var token = loginJson.RootElement.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var protectedResponse = await client.GetAsync("/api/urls/user/all");

        Assert.Equal(HttpStatusCode.OK, protectedResponse.StatusCode);
    }
}