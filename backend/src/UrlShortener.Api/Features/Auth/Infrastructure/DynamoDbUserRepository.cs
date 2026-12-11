using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Amazon.DynamoDBv2.DocumentModel;
using Amazon.DynamoDBv2.Model;
using UrlShortener.Api.Features.Auth.Domain;
using UrlShortener.Api.Features.Auth.Infrastructure;

namespace UrlShortener.Api.Features.Auth.Infrastructure;

public class DynamoDbUserRepository : IUserRepository
{
    private readonly IDynamoDBContext _db;
    private readonly IAmazonDynamoDB _client;
    private static string _tableName = "Users";

    public DynamoDbUserRepository(IDynamoDBContext db, IAmazonDynamoDB client)
    {
        _db = db;
        _client = client;
    }

    public static void SetTableName(string tableName) => _tableName = tableName;

    public async Task<User?> GetByUsernameAsync(string username)
    {
        var search = _db.QueryAsync<UserItem>(
            username,
            new QueryConfig
            {
                OverrideTableName = _tableName,
                IndexName = "UsernameIndex",
                ConsistentRead = false
            });

        var users = await search.GetRemainingAsync();
        return users.FirstOrDefault()?.ToDomain();
    }

    public async Task<User?> GetByEmailAsync(string email)
    {
        // Note: In production, add a GSI on Email for efficient queries
        // For now, use scan with filter (acceptable for low user counts)
        var response = await _client.ScanAsync(new ScanRequest
        {
            TableName = _tableName,
            FilterExpression = "Email = :email",
            ExpressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                [":email"] = new AttributeValue { S = email }
            }
        });

        var users = new List<UserItem>();
        foreach (var item in response.Items)
        {
            var doc = Document.FromAttributeMap(item);
            users.Add(_db.FromDocument<UserItem>(doc));
        }

        return users.FirstOrDefault()?.ToDomain();
    }

    public async Task<User?> GetByIdAsync(string userId)
    {
        var item = await _db.LoadAsync<UserItem>(userId, new DynamoDBOperationConfig { OverrideTableName = _tableName });
        return item?.ToDomain();
    }

    public Task SaveAsync(User user)
    {
        return _db.SaveAsync(user.ToItem(), new DynamoDBOperationConfig { OverrideTableName = _tableName });
    }

    // Internal DTO for DynamoDB mapping
    [DynamoDBTable("Users")]
    internal class UserItem
    {
        [DynamoDBHashKey]
        public string UserId { get; set; } = string.Empty;

        [DynamoDBGlobalSecondaryIndexHashKey("UsernameIndex")]
        public string Username { get; set; } = string.Empty;

        public string PasswordHash { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = "User";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;

        public User ToDomain()
        {
            var user = new User();
            typeof(User).GetProperty("UserId")!.SetValue(user, UserId);
            typeof(User).GetProperty("Username")!.SetValue(user, Username);
            typeof(User).GetProperty("Email")!.SetValue(user, Email);
            typeof(User).GetProperty("PasswordHash")!.SetValue(user, PasswordHash);
            typeof(User).GetProperty("Role")!.SetValue(user, Role);
            typeof(User).GetProperty("CreatedAt")!.SetValue(user, CreatedAt);
            typeof(User).GetProperty("IsActive")!.SetValue(user, IsActive);
            return user;
        }

        public static UserItem FromDomain(User user)
        {
            return new UserItem
            {
                UserId = user.UserId,
                Username = user.Username,
                PasswordHash = user.PasswordHash,
                Email = user.Email,
                Role = user.Role,
                CreatedAt = user.CreatedAt,
                IsActive = user.IsActive
            };
        }
    }
}

// Extension methods for mapping
internal static class UserMappingExtensions
{
    public static User ToDomain(this DynamoDbUserRepository.UserItem item)
    {
        var user = new User();
        typeof(User).GetProperty("UserId")!.SetValue(user, item.UserId);
        typeof(User).GetProperty("Username")!.SetValue(user, item.Username);
        typeof(User).GetProperty("Email")!.SetValue(user, item.Email);
        typeof(User).GetProperty("PasswordHash")!.SetValue(user, item.PasswordHash);
        typeof(User).GetProperty("Role")!.SetValue(user, item.Role);
        typeof(User).GetProperty("CreatedAt")!.SetValue(user, item.CreatedAt);
        typeof(User).GetProperty("IsActive")!.SetValue(user, item.IsActive);
        return user;
    }

    public static DynamoDbUserRepository.UserItem ToItem(this User user)
    {
        return new DynamoDbUserRepository.UserItem
        {
            UserId = user.UserId,
            Username = user.Username,
            PasswordHash = user.PasswordHash,
            Email = user.Email,
            Role = user.Role,
            CreatedAt = user.CreatedAt,
            IsActive = user.IsActive
        };
    }
}