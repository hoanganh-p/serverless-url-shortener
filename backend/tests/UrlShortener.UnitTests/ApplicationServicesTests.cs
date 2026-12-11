using FluentAssertions;
using UrlShortener.Api.Features.Auth.Domain;
using UrlShortener.Api.Features.UrlManagement.Domain;
using UrlShortener.Api.Shared.Infrastructure;

namespace UrlShortener.Tests;

public class UserTests
{
    [Fact]
    public void Create_WithValidData_ShouldCreateUser()
    {
        // Arrange
        var username = "testuser";
        var email = "test@example.com";
        var passwordHash = "hashed-password";

        // Act
        var user = User.Create(username, email, passwordHash);

        // Assert
        user.Should().NotBeNull();
        user.Username.Should().Be(username);
        user.Email.Should().Be(email);
        user.PasswordHash.Should().Be(passwordHash);
        user.UserId.Should().NotBeNullOrEmpty();
        user.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
        user.IsActive.Should().BeTrue();
        user.Role.Should().Be("User");
    }

    [Fact]
    public void Create_WithEmptyUsername_ShouldStillCreateUser()
    {
        // Act
        var user = User.Create("", "test@example.com", "hashed");

        // Assert
        user.Username.Should().Be("");
    }

    [Fact]
    public void Deactivate_ShouldSetIsActiveToFalse()
    {
        // Arrange
        var user = User.Create("testuser", "test@example.com", "hashed");

        // Act
        user.Deactivate();

        // Assert
        user.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Activate_ShouldSetIsActiveToTrue()
    {
        // Arrange
        var user = User.Create("testuser", "test@example.com", "hashed");
        user.Deactivate();

        // Act
        user.Activate();

        // Assert
        user.IsActive.Should().BeTrue();
    }
}

public class ShortUrlTests
{
    [Fact]
    public void Create_WithValidData_ShouldCreateShortUrl()
    {
        // Arrange
        var shortCode = "abc1234";
        var originalUrl = "https://example.com";
        var userId = "user-123";

        // Act
        var url = ShortUrl.Create(shortCode, originalUrl, userId);

        // Assert
        url.Should().NotBeNull();
        url.ShortCode.Should().Be(shortCode);
        url.OriginalUrl.Should().Be(originalUrl);
        url.UserId.Should().Be(userId);
        url.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
        url.IsActive.Should().BeTrue();
        url.TotalClicks.Should().Be(0);
    }

    [Fact]
    public void Create_WithoutUserId_ShouldHaveNullUserId()
    {
        // Act
        var url = ShortUrl.Create("abc1234", "https://example.com");

        // Assert
        url.UserId.Should().BeNull();
    }

    [Fact]
    public void UpdateUrl_ShouldUpdateOriginalUrl()
    {
        // Arrange
        var url = ShortUrl.Create("abc1234", "https://old.com", "user-1");
        var newUrl = "https://new-example.com";

        // Act
        url.UpdateUrl(newUrl);

        // Assert
        url.OriginalUrl.Should().Be(newUrl);
    }

    [Fact]
    public void Deactivate_ShouldSetIsActiveToFalse()
    {
        // Arrange
        var url = ShortUrl.Create("abc1234", "https://example.com", "user-1");

        // Act
        url.Deactivate();

        // Assert
        url.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Activate_ShouldSetIsActiveToTrue()
    {
        // Arrange
        var url = ShortUrl.Create("abc1234", "https://example.com", "user-1");
        url.Deactivate();

        // Act
        url.Activate();

        // Assert
        url.IsActive.Should().BeTrue();
    }

    [Fact]
    public void IncrementClicks_ShouldIncreaseTotalClicks()
    {
        // Arrange
        var url = ShortUrl.Create("abc1234", "https://example.com", "user-1");

        // Act
        url.IncrementClicks();
        url.IncrementClicks();

        // Assert
        url.TotalClicks.Should().Be(2);
    }
}

public class IdGeneratorTests
{
    [Fact]
    public void GenerateShortCode_ShouldReturn7CharacterString()
    {
        // Act
        var code = IdGenerator.GenerateShortCode();

        // Assert
        code.Should().HaveLength(7);
    }

    [Fact]
    public void GenerateShortCode_ShouldOnlyContainBase62Chars()
    {
        // Act
        var code = IdGenerator.GenerateShortCode();

        // Assert
        code.Should().MatchRegex("^[0-9a-zA-Z]{7}$");
    }

    [Fact]
    public void GenerateShortCode_ShouldGenerateDifferentCodes()
    {
        // Act
        var codes = new HashSet<string>();
        for (int i = 0; i < 1000; i++)
        {
            codes.Add(IdGenerator.GenerateShortCode());
        }

        // Assert - with 62^7 possible combinations, collisions should be extremely rare
        codes.Should().HaveCount(1000);
    }
}