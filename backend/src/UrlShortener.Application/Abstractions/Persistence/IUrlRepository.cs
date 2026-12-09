using UrlShortener.Domain.Entities;

namespace UrlShortener.Application.Abstractions.Persistence;

public interface IUrlRepository
{
    Task<ShortUrl?> GetByShortCodeAsync(string shortCode);
    Task<bool> AddAsync(ShortUrl url);
    Task<IEnumerable<ShortUrl>> GetAllForUserAsync(string userId);
    Task UpdateAsync(ShortUrl url);
    Task DeleteAsync(ShortUrl url);
    Task<ShortUrl?> IncrementClicksAsync(string shortCode);
}
