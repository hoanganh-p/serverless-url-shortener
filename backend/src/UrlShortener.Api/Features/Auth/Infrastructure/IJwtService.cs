namespace UrlShortener.Api.Features.Auth.Infrastructure;

public interface IJwtService
{
    string GenerateToken(string userId, string username, IEnumerable<string>? roles = null);
}