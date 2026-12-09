namespace UrlShortener.Domain.Entities;

public class User
{
    // Properties with private setters - entity protects its invariants
    public string UserId { get; private set; } = string.Empty;
    public string Username { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string Role { get; private set; } = "User";
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public bool IsActive { get; private set; } = true;

    // Parameterless constructor for ORM/DynamoDB mapping
    private User() { }

    // Internal constructor for factory methods (called from Application layer)
    internal User(string userId, string username, string email, string passwordHash)
    {
        UserId = userId;
        Username = username;
        Email = email;
        PasswordHash = passwordHash;
        Role = "User";
        CreatedAt = DateTime.UtcNow;
        IsActive = true;
    }

    // Factory method - creates user with hashed password
    public static User Create(string username, string email, string passwordHash)
    {
        return new User(Guid.NewGuid().ToString(), username, email, passwordHash);
    }

    // Domain methods - encapsulate behavior
    public void UpdatePassword(string newPasswordHash) => PasswordHash = newPasswordHash;
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}
