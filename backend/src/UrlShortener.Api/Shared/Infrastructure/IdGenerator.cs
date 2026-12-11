namespace UrlShortener.Api.Shared.Infrastructure;

public static class IdGenerator
{
    private static readonly char[] Base62Chars = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();
    private const int DefaultLength = 7;

    public static string GenerateShortCode(int length = DefaultLength)
    {
        Span<byte> buffer = stackalloc byte[length];
        System.Security.Cryptography.RandomNumberGenerator.Fill(buffer);

        var builder = new System.Text.StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            builder.Append(Base62Chars[buffer[i] % Base62Chars.Length]);
        }

        return builder.ToString();
    }

    public static string GenerateUserId() => Guid.NewGuid().ToString();
}