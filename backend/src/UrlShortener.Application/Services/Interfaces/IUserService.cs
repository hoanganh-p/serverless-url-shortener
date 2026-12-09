using UrlShortener.Application.Services;
using UrlShortener.Domain.Entities;

namespace UrlShortener.Application.Services.Interfaces;

public interface IUserService
{
    Task<User?> GetUserByUsernameAsync(string username);
    Task<User?> GetUserByIdAsync(string userId);
    Task<CreateUserResult> CreateUserAsync(string username, string email, string plainPassword);
    Task<User?> AuthenticateAsync(string username, string password);
    Task<bool> ValidateUserCredentialsAsync(string username, string password); // Legacy
}
