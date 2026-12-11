using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DataModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UrlShortener.Api.Features.Auth.Infrastructure;
using UrlShortener.Api.Features.UrlManagement.Infrastructure;
using UrlShortener.Api.Observability;

namespace UrlShortener.Api.Shared.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDefaultAWSOptions(configuration.GetAWSOptions());
        services.AddAWSService<IAmazonDynamoDB>();

        // Get table names from environment variables (set by Terraform)
        var usersTableName = configuration["DYNAMODB_USERS_TABLE"] ?? "Users";
        var urlsTableName = configuration["DYNAMODB_URLS_TABLE"] ?? "Urls";

        // Set static table names on repository classes
        DynamoDbUserRepository.SetTableName(usersTableName);
        DynamoDbUrlRepository.SetTableName(urlsTableName);

        services.AddScoped<IDynamoDBContext>(provider =>
        {
            var client = provider.GetRequiredService<IAmazonDynamoDB>();
            var config = new DynamoDBContextConfig
            {
                Conversion = DynamoDBEntryConversion.V2,
                ConsistentRead = true
            };
#pragma warning disable CS0618
            return new DynamoDBContext(client, config);
#pragma warning restore CS0618
        });

        // Register repositories
        services.AddScoped<IUserRepository, DynamoDbUserRepository>();
        services.AddScoped<IUrlRepository, DynamoDbUrlRepository>();

        // Register security services
        services.AddScoped<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<IJwtService, JwtService>();

        // Add JwtOptions
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Add metrics
        services.AddSingleton<UrlShortenerMetrics>();

        return services;
    }
}