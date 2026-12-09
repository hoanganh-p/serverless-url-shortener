using Amazon.DynamoDBv2.DataModel;
using Amazon.DynamoDBv2.DocumentModel;
using UrlShortener.Application.Abstractions.Persistence;
using UrlShortener.Domain.Entities;
using UrlShortener.Infrastructure.Persistence.Models;

namespace UrlShortener.Infrastructure.Persistence;

public class DynamoDbUserRepository : IUserRepository
{
    private readonly IDynamoDBContext _db;

    public DynamoDbUserRepository(IDynamoDBContext db)
    {
        _db = db;
    }

    public async Task<User?> GetByUsernameAsync(string username)
    {
        var search = _db.QueryAsync<UserItem>(
            username,
            new QueryConfig
            {
                OverrideTableName = UserItem.TableName,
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
        var scanConfig = new ScanConfig
        {
            OverrideTableName = UserItem.TableName,
            AttributesToGet = new List<string> { "UserId", "Username", "PasswordHash", "Email", "Role", "CreatedAt", "IsActive" }
        };

        var filter = new ScanFilter("Email", ScanOperator.Equal, email);
        var search = _db.FromScanAsync<UserItem>(scanConfig);
        search = _db.FromScanAsync<UserItem>(scanConfig, filter);

        var users = await search.GetRemainingAsync();
        return users.FirstOrDefault()?.ToDomain();
    }

    public async Task<User?> GetByIdAsync(string userId)
    {
        var item = await _db.LoadAsync<UserItem>(userId, new DynamoDBOperationConfig { OverrideTableName = UserItem.TableName });
        return item?.ToDomain();
    }

    public Task SaveAsync(User user)
    {
        return _db.SaveAsync(user.ToItem(), new DynamoDBOperationConfig { OverrideTableName = UserItem.TableName });
    }
}
