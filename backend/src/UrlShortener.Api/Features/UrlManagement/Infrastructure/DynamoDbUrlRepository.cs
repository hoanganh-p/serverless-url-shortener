using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Amazon.DynamoDBv2.Model;
using UrlShortener.Api.Features.UrlManagement.Domain;
using UrlShortener.Api.Features.UrlManagement.Infrastructure;

namespace UrlShortener.Api.Features.UrlManagement.Infrastructure;

public class DynamoDbUrlRepository : IUrlRepository
{
    private readonly IDynamoDBContext _db;
    private readonly IAmazonDynamoDB _client;
    private static string _tableName = "Urls";

    public DynamoDbUrlRepository(IDynamoDBContext db, IAmazonDynamoDB client)
    {
        _db = db;
        _client = client;
    }

    public static void SetTableName(string tableName) => _tableName = tableName;

    public async Task<ShortUrl?> GetByShortCodeAsync(string shortCode)
    {
        var item = await _db.LoadAsync<ShortUrlItem>(shortCode, new DynamoDBOperationConfig { OverrideTableName = _tableName });
        return item?.ToDomain();
    }

    public async Task<bool> AddAsync(ShortUrl url)
    {
        try
        {
            var item = new Dictionary<string, AttributeValue>
            {
                ["ShortCode"] = new() { S = url.ShortCode },
                ["OriginalUrl"] = new() { S = url.OriginalUrl },
                ["CreatedAt"] = new() { S = url.CreatedAt.ToString("O") },
                ["IsActive"] = new() { BOOL = url.IsActive },
                ["TotalClicks"] = new() { N = "0" }
            };

            if (!string.IsNullOrWhiteSpace(url.UserId))
            {
                item["UserId"] = new AttributeValue { S = url.UserId };
            }

            await _client.PutItemAsync(new PutItemRequest
            {
                TableName = _tableName,
                Item = item,
                ConditionExpression = "attribute_not_exists(ShortCode)"
            });
            return true;
        }
        catch (ConditionalCheckFailedException)
        {
            return false;
        }
    }

    public async Task<IEnumerable<ShortUrl>> GetAllForUserAsync(string userId)
    {
        var search = _db.QueryAsync<ShortUrlItem>(
            userId,
            new QueryConfig
            {
                OverrideTableName = _tableName,
                IndexName = "UserIdIndex",
                ConsistentRead = false
            });
        var items = await search.GetRemainingAsync();

        return items
            .Select(x => x.ToDomain())
            .OrderByDescending(x => x.CreatedAt);
    }

    public Task UpdateAsync(ShortUrl url)
    {
        return _db.SaveAsync(url.ToItem(), new DynamoDBOperationConfig { OverrideTableName = _tableName });
    }

    public Task DeleteAsync(ShortUrl url)
    {
        return _db.DeleteAsync(url.ToItem(), new DynamoDBOperationConfig { OverrideTableName = _tableName });
    }

    public async Task<ShortUrl?> IncrementClicksAsync(string shortCode)
    {
        try
        {
            var response = await _client.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = _tableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    ["ShortCode"] = new() { S = shortCode }
                },
                UpdateExpression = "SET TotalClicks = if_not_exists(TotalClicks, :zero) + :one",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":zero"] = new() { N = "0" },
                    [":one"] = new() { N = "1" }
                },
                ConditionExpression = "attribute_exists(ShortCode)",
                ReturnValues = ReturnValue.ALL_NEW
            });

            var attributes = response.Attributes;
            return new ShortUrl
            {
                ShortCode = attributes["ShortCode"].S,
                OriginalUrl = attributes["OriginalUrl"].S,
                UserId = attributes.TryGetValue("UserId", out var userId) && !string.IsNullOrEmpty(userId.S)
                    ? userId.S
                    : null,
                CreatedAt = DateTime.Parse(attributes["CreatedAt"].S),
                IsActive = attributes["IsActive"].BOOL.GetValueOrDefault(),
                TotalClicks = long.Parse(attributes["TotalClicks"].N)
            };
        }
        catch (ConditionalCheckFailedException)
        {
            return null;
        }
    }

    // Internal DTO for DynamoDB mapping
    [DynamoDBTable("Urls")]
    internal class ShortUrlItem
    {
        [DynamoDBHashKey]
        public string ShortCode { get; set; } = string.Empty;

        [DynamoDBGlobalSecondaryIndexHashKey("UserIdIndex")]
        public string? UserId { get; set; }

        public string OriginalUrl { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;
        public long TotalClicks { get; set; } = 0;

        public ShortUrl ToDomain()
        {
            var url = new ShortUrl();
            typeof(ShortUrl).GetProperty("ShortCode")!.SetValue(url, ShortCode);
            typeof(ShortUrl).GetProperty("OriginalUrl")!.SetValue(url, OriginalUrl);
            typeof(ShortUrl).GetProperty("UserId")!.SetValue(url, UserId);
            typeof(ShortUrl).GetProperty("CreatedAt")!.SetValue(url, CreatedAt);
            typeof(ShortUrl).GetProperty("IsActive")!.SetValue(url, IsActive);
            typeof(ShortUrl).GetProperty("TotalClicks")!.SetValue(url, TotalClicks);
            return url;
        }
    }
}

// Extension methods for mapping
internal static class ShortUrlMappingExtensions
{
    public static ShortUrl ToDomain(this DynamoDbUrlRepository.ShortUrlItem item)
    {
        var url = new ShortUrl();
        typeof(ShortUrl).GetProperty("ShortCode")!.SetValue(url, item.ShortCode);
        typeof(ShortUrl).GetProperty("OriginalUrl")!.SetValue(url, item.OriginalUrl);
        typeof(ShortUrl).GetProperty("UserId")!.SetValue(url, item.UserId);
        typeof(ShortUrl).GetProperty("CreatedAt")!.SetValue(url, item.CreatedAt);
        typeof(ShortUrl).GetProperty("IsActive")!.SetValue(url, item.IsActive);
        typeof(ShortUrl).GetProperty("TotalClicks")!.SetValue(url, item.TotalClicks);
        return url;
    }

    public static DynamoDbUrlRepository.ShortUrlItem ToItem(this ShortUrl url)
    {
        return new DynamoDbUrlRepository.ShortUrlItem
        {
            ShortCode = url.ShortCode,
            OriginalUrl = url.OriginalUrl,
            UserId = url.UserId,
            CreatedAt = url.CreatedAt,
            IsActive = url.IsActive,
            TotalClicks = url.TotalClicks
        };
    }
}