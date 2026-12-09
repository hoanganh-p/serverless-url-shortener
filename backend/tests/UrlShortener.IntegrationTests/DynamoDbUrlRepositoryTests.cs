using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using FluentAssertions;
using UrlShortener.Domain.Entities;
using UrlShortener.Infrastructure.Persistence;
using UrlShortener.Infrastructure.Persistence.Models;

namespace UrlShortener.IntegrationTests;

public sealed class LocalStackDynamoDbFixture : IAsyncLifetime
{
    private readonly IAmazonDynamoDB _client;
    private readonly DynamoDBContext _context;

    public string TableName { get; } = $"url-shortener-test-{Guid.NewGuid():N}";
    public string UsersTableName { get; } = $"url-shortener-users-test-{Guid.NewGuid():N}";

    public LocalStackDynamoDbFixture()
    {
        var endpoint = Environment.GetEnvironmentVariable("DYNAMODB_ENDPOINT_URL")
            ?? throw new InvalidOperationException("Set DYNAMODB_ENDPOINT_URL to a running LocalStack endpoint.");

        _client = new AmazonDynamoDBClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonDynamoDBConfig
            {
                ServiceURL = endpoint,
                AuthenticationRegion = "us-east-1"
            });
        _context = new DynamoDBContextBuilder()
            .WithDynamoDBClient(() => _client)
            .ConfigureContext(config =>
            {
                config.Conversion = DynamoDBEntryConversion.V2;
                config.ConsistentRead = true;
            })
            .Build();
    }

    public async Task InitializeAsync()
    {
        await _client.CreateTableAsync(new CreateTableRequest
        {
            TableName = TableName,
            AttributeDefinitions =
            [
                new AttributeDefinition("ShortCode", ScalarAttributeType.S),
                new AttributeDefinition("UserId", ScalarAttributeType.S)
            ],
            KeySchema = [new KeySchemaElement("ShortCode", KeyType.HASH)],
            GlobalSecondaryIndexes =
            [
                new GlobalSecondaryIndex
                {
                    IndexName = "UserIdIndex",
                    KeySchema = [new KeySchemaElement("UserId", KeyType.HASH)],
                    Projection = new Projection { ProjectionType = ProjectionType.ALL }
                }
            ],
            BillingMode = BillingMode.PAY_PER_REQUEST
        });

        await _client.CreateTableAsync(new CreateTableRequest
        {
            TableName = UsersTableName,
            AttributeDefinitions =
            [
                new AttributeDefinition("UserId", ScalarAttributeType.S),
                new AttributeDefinition("Username", ScalarAttributeType.S)
            ],
            KeySchema = [new KeySchemaElement("UserId", KeyType.HASH)],
            GlobalSecondaryIndexes =
            [
                new GlobalSecondaryIndex
                {
                    IndexName = "UsernameIndex",
                    KeySchema = [new KeySchemaElement("Username", KeyType.HASH)],
                    Projection = new Projection { ProjectionType = ProjectionType.ALL }
                }
            ],
            BillingMode = BillingMode.PAY_PER_REQUEST
        });

        await WaitForIndexesAsync(TableName, "UserIdIndex");
        await WaitForIndexesAsync(UsersTableName, "UsernameIndex");
    }

    private async Task WaitForIndexesAsync(string tableName, string indexName)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            try
            {
                var response = await _client.DescribeTableAsync(tableName);
                if (response.Table.TableStatus == TableStatus.ACTIVE &&
                    response.Table.GlobalSecondaryIndexes?.Any(index =>
                        index.IndexName == indexName && index.IndexStatus == IndexStatus.ACTIVE) == true)
                {
                    return;
                }
            }
            catch (ResourceNotFoundException) when (attempt < 59)
            {
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }

        throw new TimeoutException($"DynamoDB index {indexName} on table {tableName} did not become active.");
    }

    public DynamoDbUrlRepository CreateRepository()
    {
        ShortUrlItem.TableName = TableName;
        return new DynamoDbUrlRepository(_context, _client);
    }

    public DynamoDbUserRepository CreateUserRepository()
    {
        UserItem.TableName = UsersTableName;
        return new DynamoDbUserRepository(_context);
    }

    public async Task DisposeAsync()
    {
        try
        {
            await _client.DeleteTableAsync(TableName);
            await _client.DeleteTableAsync(UsersTableName);
        }
        catch (ResourceNotFoundException)
        {
        }
        finally
        {
            _client.Dispose();
        }
    }
}

public sealed class DynamoDbUrlRepositoryTests : IClassFixture<LocalStackDynamoDbFixture>
{
    private readonly LocalStackDynamoDbFixture _fixture;

    public DynamoDbUrlRepositoryTests(LocalStackDynamoDbFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AddAsync_PersistsUrlAndRejectsDuplicateShortCode()
    {
        var repository = _fixture.CreateRepository();
        var url = new ShortUrl
        {
            ShortCode = Guid.NewGuid().ToString("N")[..7],
            OriginalUrl = "https://example.com",
            UserId = "test-user",
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };

        (await repository.AddAsync(url)).Should().BeTrue();
        (await repository.AddAsync(url)).Should().BeFalse();

        var stored = await repository.GetByShortCodeAsync(url.ShortCode);
        stored.Should().NotBeNull();
        stored!.OriginalUrl.Should().Be(url.OriginalUrl);
        stored.UserId.Should().Be(url.UserId);
        stored.TotalClicks.Should().Be(0);
    }

    [Fact]
    public async Task IncrementClicksAsync_IncrementsAtomicallyAndReturnsNullForMissingCode()
    {
        var repository = _fixture.CreateRepository();
        var url = new ShortUrl
        {
            ShortCode = Guid.NewGuid().ToString("N")[..7],
            OriginalUrl = "https://example.com",
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };
        await repository.AddAsync(url);

        var firstIncrement = await repository.IncrementClicksAsync(url.ShortCode);
        var secondIncrement = await repository.IncrementClicksAsync(url.ShortCode);
        var missing = await repository.IncrementClicksAsync(Guid.NewGuid().ToString("N")[..7]);

        firstIncrement!.TotalClicks.Should().Be(1);
        secondIncrement!.TotalClicks.Should().Be(2);
        missing.Should().BeNull();
    }

    [Fact]
    public async Task GetAllForUserAsync_QueriesUserIndexAndSortsNewestFirst()
    {
        var repository = _fixture.CreateRepository();
        var userId = Guid.NewGuid().ToString("N");
        var older = new ShortUrl
        {
            ShortCode = Guid.NewGuid().ToString("N")[..7],
            OriginalUrl = "https://older.example.com",
            UserId = userId,
            CreatedAt = DateTime.UtcNow.AddMinutes(-2)
        };
        var newer = new ShortUrl
        {
            ShortCode = Guid.NewGuid().ToString("N")[..7],
            OriginalUrl = "https://newer.example.com",
            UserId = userId,
            CreatedAt = DateTime.UtcNow
        };
        var anotherUsersUrl = new ShortUrl
        {
            ShortCode = Guid.NewGuid().ToString("N")[..7],
            OriginalUrl = "https://other.example.com",
            UserId = "another-user",
            CreatedAt = DateTime.UtcNow
        };

        await repository.AddAsync(older);
        await repository.AddAsync(newer);
        await repository.AddAsync(anotherUsersUrl);

        var results = await repository.GetAllForUserAsync(userId);

        results.Select(url => url.ShortCode).Should().Equal(newer.ShortCode, older.ShortCode);
    }
}

public sealed class DynamoDbUserRepositoryTests : IClassFixture<LocalStackDynamoDbFixture>
{
    private readonly LocalStackDynamoDbFixture _fixture;

    public DynamoDbUserRepositoryTests(LocalStackDynamoDbFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetByUsernameAsync_QueriesUsernameIndex()
    {
        var repository = _fixture.CreateUserRepository();
        var user = new User
        {
            UserId = Guid.NewGuid().ToString("N"),
            Username = $"user-{Guid.NewGuid():N}",
            PasswordHash = "hash",
            Email = "user@example.com"
        };

        await repository.SaveAsync(user);

        var result = await repository.GetByUsernameAsync(user.Username);

        result.Should().NotBeNull();
        result!.UserId.Should().Be(user.UserId);
    }
}
