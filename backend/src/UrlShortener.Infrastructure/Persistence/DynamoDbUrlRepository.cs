using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Amazon.DynamoDBv2.Model;
using UrlShortener.Application.Abstractions.Persistence;
using UrlShortener.Domain.Entities;
using UrlShortener.Infrastructure.Persistence.Models;

namespace UrlShortener.Infrastructure.Persistence;

public class DynamoDbUrlRepository : IUrlRepository
{
    private readonly IDynamoDBContext _db;
    private readonly IAmazonDynamoDB _client;

    public DynamoDbUrlRepository(IDynamoDBContext db, IAmazonDynamoDB client)
    {
        _db = db;
        _client = client;
    }

    public async Task<ShortUrl?> GetByShortCodeAsync(string shortCode)
    {
        var item = await _db.LoadAsync<ShortUrlItem>(shortCode, new DynamoDBOperationConfig { OverrideTableName = ShortUrlItem.TableName });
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
                TableName = ShortUrlItem.TableName,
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
                OverrideTableName = ShortUrlItem.TableName,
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
        return _db.SaveAsync(url.ToItem(), new DynamoDBOperationConfig { OverrideTableName = ShortUrlItem.TableName });
    }

    public Task DeleteAsync(ShortUrl url)
    {
        return _db.DeleteAsync(url.ToItem(), new DynamoDBOperationConfig { OverrideTableName = ShortUrlItem.TableName });
    }

    public async Task<ShortUrl?> IncrementClicksAsync(string shortCode)
    {
        try
        {
            var response = await _client.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = ShortUrlItem.TableName,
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
}
