using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using UrlShortener.Api.DTOs;
using UrlShortener.Application.Abstractions.Security;
using UrlShortener.Application.Options;
using UrlShortener.Application.Services;
using UrlShortener.Application.Services.Interfaces;

namespace UrlShortener.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IJwtService _jwtService;
    private readonly IUserService _userService;
    private readonly JwtOptions _jwtOptions;

    public AuthController(IJwtService jwtService, IUserService userService, IOptions<JwtOptions> jwtOptions)
    {
        _jwtService = jwtService;
        _userService = userService;
        _jwtOptions = jwtOptions.Value;
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        // ModelState validation from [Required] attributes on DTO
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        // Single round-trip: AuthenticateAsync returns User if valid, null if not
        var user = await _userService.AuthenticateAsync(request.Username, request.Password);
        if (user == null)
        {
            return Unauthorized(new { message = "Invalid username or password" });
        }

        var token = _jwtService.GenerateToken(
            userId: user.UserId,
            username: user.Username,
            roles: new[] { user.Role });

        return Ok(new LoginResponse
        {
            Token = token,
            Username = user.Username,
            ExpiresAt = DateTime.UtcNow.AddMinutes(_jwtOptions.ExpirationInMinutes)
        });
    }

    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        // ModelState validation from Data Annotations on DTO
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var result = await _userService.CreateUserAsync(request.Username, request.Email, request.Password);
        if (result.IsDuplicate)
        {
            return Conflict(new { message = result.ErrorMessage });
        }
        if (result.IsFailure)
        {
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { message = "Registration failed. Please try again." });
        }

        return StatusCode(StatusCodes.Status201Created,
            new { message = "User registered successfully", userId = result.User!.UserId });
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetCurrentUser()
    {
        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var user = await _userService.GetUserByIdAsync(userId);
        if (user == null)
        {
            return NotFound(new { message = "User not found" });
        }

        return Ok(new
        {
            userId = user.UserId,
            username = user.Username,
            email = user.Email,
            role = user.Role,
            createdAt = user.CreatedAt
        });
    }
}
