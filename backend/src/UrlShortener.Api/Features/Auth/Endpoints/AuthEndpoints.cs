using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using UrlShortener.Api.Features.Auth.Domain;
using UrlShortener.Api.Features.Auth.DTOs;
using UrlShortener.Api.Features.Auth.Infrastructure;
using UrlShortener.Api.Shared.Domain;

namespace UrlShortener.Api.Features.Auth.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth")
            .WithTags("Authentication")
            .WithOpenApi();

        group.MapPost("/register", RegisterAsync)
            .RequireRateLimiting("auth")
            .WithName("Register")
            .Produces<RegisterResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status500InternalServerError);

        group.MapPost("/login", LoginAsync)
            .RequireRateLimiting("auth")
            .WithName("Login")
            .Produces<LoginResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet("/me", GetCurrentUserAsync)
            .RequireAuthorization()
            .WithName("GetCurrentUser")
            .Produces<CurrentUserResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> RegisterAsync(
        [FromBody] RegisterRequest request,
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        HttpContext httpContext)
    {
        // Manual validation since minimal API doesn't have ModelState by default
        var validationResults = new List<ValidationResult>();
        var context = new ValidationContext(request);
        if (!Validator.TryValidateObject(request, context, validationResults, true))
        {
            var errors = validationResults.ToDictionary(
                v => v.MemberNames.FirstOrDefault() ?? "",
                v => new[] { v.ErrorMessage ?? "Validation error" });
            return Results.ValidationProblem(errors);
        }

        var existingUser = await userRepository.GetByUsernameAsync(request.Username);
        if (existingUser != null)
        {
            return Results.Conflict(new { message = "Username already exists" });
        }

        var existingEmail = await userRepository.GetByEmailAsync(request.Email);
        if (existingEmail != null)
        {
            return Results.Conflict(new { message = "Email already exists" });
        }

        var passwordHash = passwordHasher.HashPassword(request.Password);
        var createdUser = User.Create(request.Username, request.Email, passwordHash);

        try
        {
            await userRepository.SaveAsync(createdUser);
            return Results.Created($"/api/auth/me", new RegisterResponse
            {
                Message = "User registered successfully",
                UserId = createdUser.UserId
            });
        }
        catch (Exception)
        {
            return Results.Problem("Registration failed. Please try again.", statusCode: 500);
        }
    }

    private static async Task<IResult> LoginAsync(
        [FromBody] LoginRequest request,
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IJwtService jwtService,
        IConfiguration configuration)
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

        var user = await userRepository.GetByUsernameAsync(request.Username);
        if (user == null || !user.IsActive)
        {
            return Results.Unauthorized();
        }

        if (!passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            return Results.Unauthorized();
        }

        var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()!;
        var token = jwtService.GenerateToken(user.UserId, user.Username, new[] { user.Role });

        return Results.Ok(new LoginResponse
        {
            Token = token,
            Username = user.Username,
            ExpiresAt = DateTime.UtcNow.AddMinutes(jwtOptions.ExpirationInMinutes)
        });
    }

    private static async Task<IResult> GetCurrentUserAsync(
        IUserRepository userRepository,
        ClaimsPrincipal user)
    {
        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Results.Unauthorized();
        }

        var foundUser = await userRepository.GetByIdAsync(userId);
        if (foundUser == null)
        {
            return Results.NotFound(new { message = "User not found" });
        }

        return Results.Ok(new CurrentUserResponse
        {
            UserId = foundUser.UserId,
            Username = foundUser.Username,
            Email = foundUser.Email,
            Role = foundUser.Role,
            CreatedAt = foundUser.CreatedAt
        });
    }
}