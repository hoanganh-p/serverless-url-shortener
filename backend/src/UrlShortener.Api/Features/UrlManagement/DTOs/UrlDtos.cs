using System.ComponentModel.DataAnnotations;

namespace UrlShortener.Api.Features.UrlManagement.DTOs;

public class CreateUrlRequest
{
    [Required]
    public string OriginalUrl { get; set; } = null!;
}

public class CreateUrlResponse
{
    public string ShortCode { get; set; } = null!;
    public string ShortUrl { get; set; } = null!;
}

public class UpdateUrlRequest
{
    [Required]
    public string OriginalUrl { get; set; } = null!;
}

public class UrlResponse
{
    public string ShortCode { get; set; } = null!;
    public string OriginalUrl { get; set; } = null!;
    public string ShortUrl { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public bool IsActive { get; set; }
    public long TotalClicks { get; set; }
}