using System.Text.Json.Serialization;

namespace UrlShortener.Api.Features.UrlManagement.Domain;

public class ShortUrl
{
    public string ShortCode { get; internal set; } = string.Empty;
    public string OriginalUrl { get; internal set; } = string.Empty;
    public string? UserId { get; internal set; }
    public DateTime CreatedAt { get; internal set; } = DateTime.UtcNow;
    public bool IsActive { get; internal set; } = true;
    public long TotalClicks { get; internal set; } = 0;

    // For DynamoDB/JSON deserialization
    [JsonConstructor]
    public ShortUrl() { }

    public ShortUrl(string shortCode, string originalUrl, string? userId)
    {
        ShortCode = shortCode;
        OriginalUrl = originalUrl;
        UserId = userId;
        CreatedAt = DateTime.UtcNow;
        IsActive = true;
        TotalClicks = 0;
    }

    public static ShortUrl Create(string shortCode, string originalUrl, string? userId = null)
    {
        return new ShortUrl(shortCode, originalUrl, userId);
    }

    public void UpdateUrl(string newOriginalUrl) => OriginalUrl = newOriginalUrl;
    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
    public void IncrementClicks() => TotalClicks++;
}