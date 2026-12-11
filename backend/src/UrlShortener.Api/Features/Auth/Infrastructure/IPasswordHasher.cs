namespace UrlShortener.Api.Features.Auth.Infrastructure;

public interface IPasswordHasher
{
    string HashPassword(string password);
    bool VerifyPassword(string password, string passwordHash);
}