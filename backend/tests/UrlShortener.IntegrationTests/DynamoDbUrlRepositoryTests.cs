using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using FluentAssertions;
using UrlShortener.Api.Features.UrlManagement.Domain;
using UrlShortener.Api.Features.UrlManagement.Infrastructure;
using UrlShortener.Api.Features.Auth.Domain;
using UrlShortener.Api.Features.Auth.Infrastructure;

namespace UrlShortener.IntegrationTests;

public sealed class LocalStackDynamoDbFixture : IAsyncLifetime
{
    private readonly IAmazonDynamoDB _client;
    private readonly IDynamoDBContext _context;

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
        var config = new DynamoDBContextConfig
        {
            Conversion = DynamoDBEntryConversion.V2,
            ConsistentRead = true
        };
        _context = new DynamoDBContext(_client, config);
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

    public IUrlRepository CreateRepository()
    {
        DynamoDbUrlRepository.SetTableName(TableName);
        return new DynamoDbUrlRepository(_context, _client);
    }

    public IUserRepository CreateUserRepository()
    {
        DynamoDbUserRepository.SetTableName(UsersTableName);
        return new DynamoDbUserRepository(_context, _client);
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
        var url = ShortUrl.Create(Guid.NewGuid().ToString("N")[..7], "https://example.com", "test-user");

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
        var url = ShortUrl.Create(Guid.NewGuid().ToString("N")[..7], "https://example.com");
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
        var older = ShortUrl.Create(Guid.NewGuid().ToString("N")[..7], "https://older.example.com", userId);
        typeof(ShortUrl).GetProperty("CreatedAt")!.SetValue(older, DateTime.UtcNow.AddMinutes(-2));

        var newer = ShortUrl.Create(Guid.NewGuid().ToString("N")[..7], "https://newer.example.com", userId);
        var anotherUsersUrl = ShortUrl.Create(Guid.NewGuid().ToString("N")[..7], "https://other.example.com", "another-user");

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
        var user = User.Create($"user-{Guid.NewGuid():N}", "user@example.com", "hash");

        await repository.SaveAsync(user);

        var result = await repository.GetByUsernameAsync(user.Username);

        result.Should().NotBeNull();
        result!.UserId.Should().Be(user.UserId);
    }
}