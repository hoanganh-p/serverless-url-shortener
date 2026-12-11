using UrlShortener.Api.Features.Auth.Endpoints;
using UrlShortener.Api.Features.UrlManagement.Endpoints;
using UrlShortener.Api.Features.Redirect.Endpoints;

namespace UrlShortener.Api.Endpoints;

public static class EndpointExtensions
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
        => AuthEndpoints.MapAuthEndpoints(app);

    public static IEndpointRouteBuilder MapUrlEndpoints(this IEndpointRouteBuilder app)
        => UrlEndpoints.MapUrlEndpoints(app);

    public static IEndpointRouteBuilder MapRedirectEndpoints(this IEndpointRouteBuilder app)
        => RedirectEndpoints.MapRedirectEndpoints(app);

    public static IEndpointRouteBuilder MapAllEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapUrlEndpoints();
        app.MapRedirectEndpoints();
        return app;
    }
}