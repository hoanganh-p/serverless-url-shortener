namespace UrlShortener.Api.Features.Auth.Infrastructure;

public class JwtOptions
{
    public const string SectionName = "JwtSettings";

    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "url-shortener-api";
    public string Audience { get; set; } = "url-shortener-client";
    public int ExpirationInMinutes { get; set; } = 60;
}