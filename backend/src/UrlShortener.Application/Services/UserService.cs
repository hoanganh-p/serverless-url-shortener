using UrlShortener.Application.Abstractions.Persistence;
using UrlShortener.Application.Abstractions.Security;
using UrlShortener.Application.Services.Interfaces;
using UrlShortener.Domain.Entities;

namespace UrlShortener.Application.Services;

public class UserService : IUserService
{
    private readonly IUserRepository _repository;
    private readonly IPasswordHasher _passwordHasher;

    public UserService(IUserRepository repository, IPasswordHasher passwordHasher)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
    }

    public Task<User?> GetUserByUsernameAsync(string username)
    {
        return _repository.GetByUsernameAsync(username);
    }

    public Task<User?> GetUserByIdAsync(string userId)
    {
        return _repository.GetByIdAsync(userId);
    }

    public async Task<CreateUserResult> CreateUserAsync(string username, string email, string plainPassword)
    {
        var existingUser = await _repository.GetByUsernameAsync(username);
        if (existingUser != null)
        {
            return CreateUserResult.Duplicate("Username already exists");
        }

        var existingEmail = await _repository.GetByEmailAsync(email);
        if (existingEmail != null)
        {
            return CreateUserResult.Duplicate("Email already exists");
        }

        var passwordHash = _passwordHasher.HashPassword(plainPassword);
        var user = User.Create(username, email, passwordHash);

        try
        {
            await _repository.SaveAsync(user);
            return CreateUserResult.Success(user);
        }
        catch (Exception ex)
        {
            return CreateUserResult.Failure(ex.Message);
        }
    }

    public async Task<User?> AuthenticateAsync(string username, string password)
    {
        var user = await _repository.GetByUsernameAsync(username);
        if (user == null || !user.IsActive)
        {
            return null;
        }

        return _passwordHasher.VerifyPassword(password, user.PasswordHash) ? user : null;
    }

    // Legacy method kept for compatibility (deprecated)
    public async Task<bool> ValidateUserCredentialsAsync(string username, string password)
    {
        var user = await AuthenticateAsync(username, password);
        return user != null;
    }
}

// Result type for CreateUserAsync - distinguishes business vs infrastructure errors
public class CreateUserResult
{
    public bool IsSuccess { get; private set; }
    public bool IsDuplicate { get; private set; }
    public bool IsFailure { get; private set; }
    public string? ErrorMessage { get; private set; }
    public User? User { get; private set; }

    private CreateUserResult() { }

    public static CreateUserResult Success(User user) => new CreateUserResult
    {
        IsSuccess = true,
        User = user
    };

    public static CreateUserResult Duplicate(string message) => new CreateUserResult
    {
        IsDuplicate = true,
        ErrorMessage = message
    };

    public static CreateUserResult Failure(string message) => new CreateUserResult
    {
        IsFailure = true,
        ErrorMessage = message
    };
}
