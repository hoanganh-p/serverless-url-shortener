using System.Text.Json.Serialization;
using UrlShortener.Api.Shared.Infrastructure;

namespace UrlShortener.Api.Features.Auth.Domain;

public class User
{
    public string UserId { get; internal set; } = string.Empty;
    public string Username { get; internal set; } = string.Empty;
    public string Email { get; internal set; } = string.Empty;
    public string PasswordHash { get; internal set; } = string.Empty;
    public string Role { get; internal set; } = "User";
    public DateTime CreatedAt { get; internal set; } = DateTime.UtcNow;
    public bool IsActive { get; internal set; } = true;

    // For DynamoDB/JSON deserialization
    [JsonConstructor]
    public User() { }

    public User(string userId, string username, string email, string passwordHash)
    {
        UserId = userId;
        Username = username;
        Email = email;
        PasswordHash = passwordHash;
        Role = "User";
        CreatedAt = DateTime.UtcNow;
        IsActive = true;
    }

    public static User Create(string username, string email, string passwordHash)
    {
        return new User(IdGenerator.GenerateUserId(), username, email, passwordHash);
    }

    public void UpdatePassword(string newPasswordHash) => PasswordHash = newPasswordHash;
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}