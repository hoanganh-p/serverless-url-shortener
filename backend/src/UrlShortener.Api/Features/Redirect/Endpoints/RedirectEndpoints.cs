using UrlShortener.Api.Features.UrlManagement.Infrastructure;
using UrlShortener.Api.Observability;
using UrlShortener.Api.Shared.Domain;

namespace UrlShortener.Api.Features.Redirect.Endpoints;

public static class RedirectEndpoints
{
    public static IEndpointRouteBuilder MapRedirectEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/{code}", RedirectToOriginalAsync)
            .WithName("RedirectToOriginal")
            .Produces(StatusCodes.Status302Found)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status410Gone)
            .WithTags("Redirect")
            .WithOpenApi();

        return app;
    }

    private static async Task<IResult> RedirectToOriginalAsync(
        string code,
        IUrlRepository urlRepository,
        UrlShortenerMetrics metrics)
    {
        var url = await urlRepository.GetByShortCodeAsync(code);
        if (url == null)
        {
            return Results.NotFound();
        }

        if (!url.IsActive)
        {
            return Results.Problem("This short URL has been deactivated", statusCode: StatusCodes.Status410Gone);
        }

        // Increment clicks asynchronously (fire-and-forget pattern for performance)
        _ = Task.Run(async () =>
        {
            try
            {
                await urlRepository.IncrementClicksAsync(code);
            }
            catch
            {
                // Log but don't fail the redirect
            }
        });

        metrics.RecordRedirect();

        return Results.Redirect(url.OriginalUrl);
    }
}