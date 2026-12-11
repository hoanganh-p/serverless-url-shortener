using UrlShortener.Api.Features.UrlManagement.Infrastructure;
using UrlShortener.Api.Features.Auth.Infrastructure;
using UrlShortener.Api.Features.UrlManagement.Domain;
using UrlShortener.Api.Features.Auth.Domain;

namespace UrlShortener.IntegrationTests;

public sealed class InMemoryUrlRepository : IUrlRepository
{
    private readonly Dictionary<string, ShortUrl> _urls = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    public Task<ShortUrl?> GetByShortCodeAsync(string shortCode)
    {
        lock (_sync)
        {
            _urls.TryGetValue(shortCode, out var url);
            return Task.FromResult(url);
        }
    }

    public Task<bool> AddAsync(ShortUrl url)
    {
        lock (_sync)
        {
            return Task.FromResult(_urls.TryAdd(url.ShortCode, url));
        }
    }

    public Task<IEnumerable<ShortUrl>> GetAllForUserAsync(string userId)
    {
        lock (_sync)
        {
            IEnumerable<ShortUrl> urls = _urls.Values
                .Where(url => url.UserId == userId)
                .OrderByDescending(url => url.CreatedAt)
                .ToArray();
            return Task.FromResult(urls);
        }
    }

    public Task UpdateAsync(ShortUrl url)
    {
        lock (_sync)
        {
            _urls[url.ShortCode] = url;
            return Task.CompletedTask;
        }
    }

    public Task DeleteAsync(ShortUrl url)
    {
        lock (_sync)
        {
            _urls.Remove(url.ShortCode);
            return Task.CompletedTask;
        }
    }

    public Task<ShortUrl?> IncrementClicksAsync(string shortCode)
    {
        lock (_sync)
        {
            if (!_urls.TryGetValue(shortCode, out var url))
            {
                return Task.FromResult<ShortUrl?>(null);
            }

            url.IncrementClicks();
            return Task.FromResult<ShortUrl?>(url);
        }
    }

    public long ClickCountFor(string shortCode)
    {
        lock (_sync)
        {
            return _urls.TryGetValue(shortCode, out var url) ? url.TotalClicks : 0;
        }
    }
}

public sealed class InMemoryUserRepository : IUserRepository
{
    private readonly Dictionary<string, User> _usersById = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    public Task<User?> GetByUsernameAsync(string username)
    {
        lock (_sync)
        {
            return Task.FromResult(_usersById.Values.FirstOrDefault(user => user.Username == username));
        }
    }

    public Task<User?> GetByEmailAsync(string email)
    {
        lock (_sync)
        {
            return Task.FromResult(_usersById.Values.FirstOrDefault(user => user.Email == email));
        }
    }

    public Task<User?> GetByIdAsync(string userId)
    {
        lock (_sync)
        {
            _usersById.TryGetValue(userId, out var user);
            return Task.FromResult(user);
        }
    }

    public Task SaveAsync(User user)
    {
        lock (_sync)
        {
            _usersById[user.UserId] = user;
            return Task.CompletedTask;
        }
    }
}