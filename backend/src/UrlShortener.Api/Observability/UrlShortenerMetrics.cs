using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace UrlShortener.Api.Observability;

/// <summary>
/// Custom CloudWatch metrics using Embedded Metric Format (EMF).
/// CloudWatch automatically extracts metrics from structured logs.
/// </summary>
public sealed class UrlShortenerMetrics
{
    private readonly ILogger<UrlShortenerMetrics> _logger;
    private readonly string _environment;

    public UrlShortenerMetrics(ILogger<UrlShortenerMetrics> logger, IConfiguration configuration)
    {
        _logger = logger;
        _environment = configuration["ASPNETCORE_ENVIRONMENT"] ?? "Development";
    }

    private void EmitMetric(string metricName, int value = 1, string unit = "Count")
    {
        var emf = new
        {
            _aws = new
            {
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                CloudWatchMetrics = new[]
                {
                    new
                    {
                        Namespace = "UrlShortener",
                        Dimensions = new[] { new[] { "Environment" } },
                        Metrics = new[]
                        {
                            new { Name = metricName, Unit = unit }
                        }
                    }
                }
            },
            Environment = _environment
        };

        var emfDict = new Dictionary<string, object>
        {
            ["_aws"] = emf._aws,
            ["Environment"] = _environment,
            [metricName] = value
        };

        _logger.LogInformation(JsonSerializer.Serialize(emfDict));
    }

    public void RecordUrlCreated() => EmitMetric("UrlsCreated");
    public void RecordRedirect() => EmitMetric("Redirects");
    public void RecordCreationError() => EmitMetric("UrlCreationErrors");
}