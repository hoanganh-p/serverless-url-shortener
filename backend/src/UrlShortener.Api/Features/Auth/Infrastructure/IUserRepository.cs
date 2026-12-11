using UrlShortener.Api.Features.Auth.Domain;

namespace UrlShortener.Api.Features.Auth.Infrastructure;

public interface IUserRepository
{
    Task<User?> GetByUsernameAsync(string username);
    Task<User?> GetByEmailAsync(string email);
    Task<User?> GetByIdAsync(string userId);
    Task SaveAsync(User user);
}