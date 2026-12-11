using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using UrlShortener.Api.Features.UrlManagement.DTOs;
using UrlShortener.Api.Features.UrlManagement.Domain;
using UrlShortener.Api.Features.UrlManagement.Infrastructure;
using UrlShortener.Api.Observability;
using UrlShortener.Api.Shared.Domain;
using UrlShortener.Api.Shared.Infrastructure;

namespace UrlShortener.Api.Features.UrlManagement.Endpoints;

public static class UrlEndpoints
{
    public static IEndpointRouteBuilder MapUrlEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/urls")
            .RequireAuthorization()
            .WithTags("URL Management")
            .WithOpenApi();

        group.MapPost("/create", CreateUrlAsync)
            .RequireRateLimiting("url-create")
            .WithName("CreateUrl")
            .Produces<CreateUrlResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet("/user/all", GetUserUrlsAsync)
            .WithName("GetUserUrls")
            .Produces<IEnumerable<UrlResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet("/{code}/details", GetUrlDetailsAsync)
            .WithName("GetUrlDetails")
            .Produces<UrlResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPut("/{code}", UpdateUrlAsync)
            .WithName("UpdateUrl")
            .Produces<UrlResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("/{code}", DeleteUrlAsync)
            .WithName("DeleteUrl")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/{code}/deactivate", DeactivateUrlAsync)
            .WithName("DeactivateUrl")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> CreateUrlAsync(
        [FromBody] CreateUrlRequest request,
        IUrlRepository urlRepository,
        UrlShortenerMetrics metrics,
        ClaimsPrincipal user,
        HttpContext httpContext)
    {
        // Manual validation
        var validationResults = new List<ValidationResult>();
        var context = new ValidationContext(request);
        if (!Validator.TryValidateObject(request, context, validationResults, true))
        {
            var errors = validationResults.ToDictionary(
                v => v.MemberNames.FirstOrDefault() ?? "",
                v => new[] { v.ErrorMessage ?? "Validation error" });
            return Results.ValidationProblem(errors);
        }

        if (!Uri.IsWellFormedUriString(request.OriginalUrl, UriKind.Absolute))
        {
            return Results.BadRequest("Invalid URL");
        }

        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        var retries = 3;
        string code = string.Empty;
        ShortUrl? createdUrl = null;

        while (retries > 0)
        {
            code = IdGenerator.GenerateShortCode();
            var url = ShortUrl.Create(code, request.OriginalUrl.Trim(), userId);

            try
            {
                if (await urlRepository.AddAsync(url))
                {
                    createdUrl = url;
                    break;
                }
            }
            catch (Exception)
            {
                // Log and retry
            }

            retries--;
        }

        if (createdUrl == null)
        {
            return Results.Problem("Failed to generate unique short code after retries.", statusCode: 500);
        }

        metrics.RecordUrlCreated();

        var baseUrl = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}";
        return Results.Created($"{baseUrl}/{createdUrl.ShortCode}", new CreateUrlResponse
        {
            ShortCode = createdUrl.ShortCode,
            ShortUrl = $"{baseUrl}/{createdUrl.ShortCode}"
        });
    }

    private static async Task<IResult> GetUserUrlsAsync(
        IUrlRepository urlRepository,
        ClaimsPrincipal user,
        HttpContext httpContext)
    {
        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        try
        {
            var urls = await urlRepository.GetAllForUserAsync(userId);
            var baseUrl = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}";

            return Results.Ok(urls.Select(u => new UrlResponse
            {
                ShortCode = u.ShortCode,
                OriginalUrl = u.OriginalUrl,
                ShortUrl = $"{baseUrl}/{u.ShortCode}",
                CreatedAt = u.CreatedAt,
                IsActive = u.IsActive,
                TotalClicks = u.TotalClicks
            }));
        }
        catch (Exception)
        {
            return Results.Problem("Error retrieving URLs", statusCode: 500);
        }
    }

    private static async Task<IResult> GetUrlDetailsAsync(
        string code,
        IUrlRepository urlRepository,
        ClaimsPrincipal user,
        HttpContext httpContext)
    {
        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        try
        {
            var url = await urlRepository.GetByShortCodeAsync(code);
            if (url == null || url.UserId != userId)
            {
                return Results.NotFound("URL not found or you don't have access");
            }

            var baseUrl = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}";
            return Results.Ok(new UrlResponse
            {
                ShortCode = url.ShortCode,
                OriginalUrl = url.OriginalUrl,
                ShortUrl = $"{baseUrl}/{url.ShortCode}",
                CreatedAt = url.CreatedAt,
                IsActive = url.IsActive,
                TotalClicks = url.TotalClicks
            });
        }
        catch (Exception)
        {
            return Results.Problem("Error retrieving URL details", statusCode: 500);
        }
    }

    private static async Task<IResult> UpdateUrlAsync(
        string code,
        [FromBody] UpdateUrlRequest request,
        IUrlRepository urlRepository,
        ClaimsPrincipal user,
        HttpContext httpContext)
    {
        // Manual validation
        var validationResults = new List<ValidationResult>();
        var context = new ValidationContext(request);
        if (!Validator.TryValidateObject(request, context, validationResults, true))
        {
            var errors = validationResults.ToDictionary(
                v => v.MemberNames.FirstOrDefault() ?? "",
                v => new[] { v.ErrorMessage ?? "Validation error" });
            return Results.ValidationProblem(errors);
        }

        if (!Uri.IsWellFormedUriString(request.OriginalUrl, UriKind.Absolute))
        {
            return Results.BadRequest("Invalid URL");
        }

        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        try
        {
            var url = await urlRepository.GetByShortCodeAsync(code);
            if (url == null || url.UserId != userId)
            {
                return Results.NotFound("URL not found or you don't have access");
            }

            url.UpdateUrl(request.OriginalUrl.Trim());
            await urlRepository.UpdateAsync(url);

            var baseUrl = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}";
            return Results.Ok(new UrlResponse
            {
                ShortCode = url.ShortCode,
                OriginalUrl = url.OriginalUrl,
                ShortUrl = $"{baseUrl}/{url.ShortCode}",
                CreatedAt = url.CreatedAt,
                IsActive = url.IsActive,
                TotalClicks = url.TotalClicks
            });
        }
        catch (Exception)
        {
            return Results.Problem("Error updating URL", statusCode: 500);
        }
    }

    private static async Task<IResult> DeleteUrlAsync(
        string code,
        IUrlRepository urlRepository,
        ClaimsPrincipal user)
    {
        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        try
        {
            var url = await urlRepository.GetByShortCodeAsync(code);
            if (url == null || url.UserId != userId)
            {
                return Results.NotFound("URL not found or you don't have access");
            }

            await urlRepository.DeleteAsync(url);
            return Results.NoContent();
        }
        catch (Exception)
        {
            return Results.Problem("Error deleting URL", statusCode: 500);
        }
    }

    private static async Task<IResult> DeactivateUrlAsync(
        string code,
        IUrlRepository urlRepository,
        ClaimsPrincipal user)
    {
        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        try
        {
            var url = await urlRepository.GetByShortCodeAsync(code);
            if (url == null || url.UserId != userId)
            {
                return Results.NotFound("URL not found or you don't have access");
            }

            url.Deactivate();
            await urlRepository.UpdateAsync(url);

            return Results.Ok(new { message = "URL deactivated successfully" });
        }
        catch (Exception)
        {
            return Results.Problem("Error deactivating URL", statusCode: 500);
        }
    }
}