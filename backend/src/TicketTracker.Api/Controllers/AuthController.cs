using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;
using TicketTracker.Api.Services;

namespace TicketTracker.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public sealed class AuthController(
    IAuthService authService,
    IHostEnvironment environment) : ControllerBase
{
    public const string RefreshCookieName = "tt_refresh";

    [HttpPost("register")]
    [Authorize(Roles = AppRoles.Admin)]
    [EnableRateLimiting("write")]
    [ProducesResponseType(typeof(AdminUserDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AdminUserDto>> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var actingAdminId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var result = await authService.RegisterUserByAdminAsync(request, actingAdminId, cancellationToken);

        if (!result.Succeeded)
        {
            if (result.ValidationErrors is not null)
            {
                foreach (var (key, errors) in result.ValidationErrors)
                {
                    foreach (var error in errors)
                    {
                        ModelState.AddModelError(key, error);
                    }
                }
            }
            return ValidationProblem(ModelState);
        }

        // Do not overwrite the acting Admin's refresh cookie when provisioning another user.
        return StatusCode(StatusCodes.Status201Created, result.User);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status423Locked)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponseDto>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await authService.LoginAsync(request, ipAddress, cancellationToken);

        if (result.IsLockedOut)
        {
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "Account temporarily locked.",
                Detail = "Too many failed sign-in attempts. Please try again later.",
                Instance = HttpContext.Request.Path
            });
        }

        if (!result.Succeeded || result.Auth is null)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid credentials.",
                Detail = "Email or password is incorrect.",
                Instance = HttpContext.Request.Path
            });
        }

        SetRefreshCookie(result.Auth.RefreshTokenRaw, result.Auth.RefreshTokenExpiresAtUtc);
        return Ok(result.Auth.Response);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponseDto>> Refresh(CancellationToken cancellationToken)
    {
        var rawToken = Request.Cookies[RefreshCookieName];
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Session expired.",
                Detail = "No refresh token cookie was provided.",
                Instance = HttpContext.Request.Path
            });
        }

        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var rotated = await authService.RefreshAsync(rawToken, ipAddress, cancellationToken);
        if (rotated is null)
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Session expired.",
                Detail = "The refresh token is invalid or has expired.",
                Instance = HttpContext.Request.Path
            });
        }

        SetRefreshCookie(rotated.RefreshTokenRaw, rotated.RefreshTokenExpiresAtUtc);
        return Ok(rotated.Response);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var rawToken = Request.Cookies[RefreshCookieName];
        if (!string.IsNullOrWhiteSpace(rawToken))
        {
            await authService.LogoutAsync(rawToken, cancellationToken);
        }

        ClearRefreshCookie();
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserInfoDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserInfoDto>> Me(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var user = await authService.GetCurrentUserAsync(userId, cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(user);
    }

    private void SetRefreshCookie(string rawToken, DateTime expiresAtUtc)
    {
        Response.Cookies.Append(RefreshCookieName, rawToken, BuildCookieOptions(expiresAtUtc));
    }

    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName, BuildCookieOptions(DateTime.UtcNow.AddDays(-1)));
    }

    private CookieOptions BuildCookieOptions(DateTime expiresAtUtc) => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps || (!environment.IsDevelopment() && !environment.IsEnvironment("Testing")),
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expiresAtUtc,
        IsEssential = true
    };
}
