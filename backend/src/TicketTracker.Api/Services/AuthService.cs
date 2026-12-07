using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TicketTracker.Api.Data;
using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;
using TicketTracker.Api.Security;

namespace TicketTracker.Api.Services;

public sealed record AuthIssueResult(AuthResponseDto Response, string RefreshTokenRaw, DateTime RefreshTokenExpiresAtUtc);

public sealed record AuthOperationResult(
    bool Succeeded,
    AuthIssueResult? Auth = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null,
    bool IsLockedOut = false);

public sealed record AdminCreateUserResult(
    bool Succeeded,
    AdminUserDto? User = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);

public interface IAuthService
{
    Task<AdminCreateUserResult> RegisterUserByAdminAsync(RegisterRequest request, string actingAdminUserId, CancellationToken cancellationToken = default);
    Task<AuthOperationResult> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken cancellationToken = default);
    Task<AuthIssueResult?> RefreshAsync(string rawRefreshToken, string? ipAddress, CancellationToken cancellationToken = default);
    Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken = default);
    Task<UserInfoDto?> GetCurrentUserAsync(string userId, CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    TicketDbContext db,
    ITokenService tokenService,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider timeProvider,
    ILogger<AuthService> logger) : IAuthService
{
    private readonly JwtOptions _jwtOptions = jwtOptions.Value;

    public async Task<AdminCreateUserResult> RegisterUserByAdminAsync(
        RegisterRequest request,
        string actingAdminUserId,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = InputSanitizer.SanitizeText(request.Email).ToLowerInvariant();
        var cleanFullName = InputSanitizer.SanitizeText(request.FullName);
        var assignedRole = string.IsNullOrWhiteSpace(request.Role) ? AppRoles.Agent : request.Role;

        var existingUser = await userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser is not null)
        {
            return new AdminCreateUserResult(
                Succeeded: false,
                ValidationErrors: new Dictionary<string, string[]>
                {
                    ["Email"] = ["An account with this email already exists."]
                });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var user = new ApplicationUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            FullName = cleanFullName,
            EmailConfirmed = true,
            CreatedAt = utcNow
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            return new AdminCreateUserResult(
                Succeeded: false,
                ValidationErrors: MapIdentityErrors(createResult.Errors));
        }

        await userManager.AddToRoleAsync(user, assignedRole);
        logger.LogInformation("Admin {AdminUserId} registered new {Role} user {UserId}.",
            actingAdminUserId, assignedRole, user.Id);

        return new AdminCreateUserResult(
            Succeeded: true,
            User: new AdminUserDto(
                user.Id,
                user.Email ?? string.Empty,
                user.FullName,
                [assignedRole],
                user.CreatedAt,
                user.LockoutEnd));
    }

    public async Task<AuthOperationResult> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = InputSanitizer.SanitizeText(request.Email).ToLowerInvariant();
        var user = await userManager.FindByEmailAsync(normalizedEmail);
        if (user is null)
        {
            return new AuthOperationResult(Succeeded: false);
        }

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);

        if (signInResult.IsLockedOut)
        {
            logger.LogWarning("Account lockout triggered for user {UserId}.", user.Id);
            return new AuthOperationResult(Succeeded: false, IsLockedOut: true);
        }

        if (!signInResult.Succeeded)
        {
            logger.LogWarning("Failed login attempt for user {UserId}.", user.Id);
            return new AuthOperationResult(Succeeded: false);
        }

        var roles = (await userManager.GetRolesAsync(user)).ToList();
        var issued = await IssueSessionAsync(user, roles, ipAddress, familyId: null, cancellationToken);
        logger.LogInformation("User {UserId} signed in.", user.Id);

        return new AuthOperationResult(Succeeded: true, Auth: issued);
    }

    public async Task<AuthIssueResult?> RefreshAsync(
        string rawRefreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return null;
        }

        var tokenHash = tokenService.HashRefreshToken(rawRefreshToken);
        var existingToken = await db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

        if (existingToken is null)
        {
            return null;
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        // Refresh token reuse detection: revoke the entire token family if a rotated/revoked token is replayed.
        if (existingToken.RevokedAtUtc is not null)
        {
            logger.LogWarning(
                "Refresh token reuse detected for user {UserId} in token family {FamilyId}; revoking family.",
                existingToken.UserId,
                existingToken.FamilyId);

            var familyTokens = await db.RefreshTokens
                .Where(rt => rt.UserId == existingToken.UserId
                             && rt.FamilyId == existingToken.FamilyId
                             && rt.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            foreach (var active in familyTokens)
            {
                active.RevokedAtUtc = utcNow;
                active.RevokedReason = "Revoked due to refresh token reuse detection.";
            }

            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (existingToken.ExpiresAtUtc <= utcNow)
        {
            existingToken.RevokedAtUtc = utcNow;
            existingToken.RevokedReason = "Expired.";
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        var newRawToken = tokenService.GenerateRefreshTokenRaw();
        var newTokenHash = tokenService.HashRefreshToken(newRawToken);
        var newExpiresAtUtc = utcNow.AddDays(_jwtOptions.RefreshTokenDays);

        existingToken.RevokedAtUtc = utcNow;
        existingToken.ReplacedByTokenHash = newTokenHash;
        existingToken.RevokedReason = "Rotated";

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = existingToken.UserId,
            TokenHash = newTokenHash,
            FamilyId = existingToken.FamilyId,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = newExpiresAtUtc,
            CreatedByIp = ipAddress
        });

        await db.SaveChangesAsync(cancellationToken);

        var roles = (await userManager.GetRolesAsync(existingToken.User)).ToList();
        var (accessToken, expiresIn) = tokenService.GenerateAccessToken(existingToken.User, roles);

        var response = new AuthResponseDto(
            accessToken,
            "Bearer",
            expiresIn,
            new UserInfoDto(
                existingToken.User.Id,
                existingToken.User.Email ?? string.Empty,
                existingToken.User.FullName,
                roles));

        return new AuthIssueResult(response, newRawToken, newExpiresAtUtc);
    }

    public async Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return;
        }

        var tokenHash = tokenService.HashRefreshToken(rawRefreshToken);
        var existingToken = await db.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash && rt.RevokedAtUtc == null, cancellationToken);

        if (existingToken is null)
        {
            return;
        }

        existingToken.RevokedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        existingToken.RevokedReason = "User signed out.";
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserInfoDto?> GetCurrentUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var roles = (await userManager.GetRolesAsync(user)).ToList();
        return new UserInfoDto(user.Id, user.Email ?? string.Empty, user.FullName, roles);
    }

    private async Task<AuthIssueResult> IssueSessionAsync(
        ApplicationUser user,
        IReadOnlyList<string> roles,
        string? ipAddress,
        string? familyId,
        CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var rawRefreshToken = tokenService.GenerateRefreshTokenRaw();
        var tokenHash = tokenService.HashRefreshToken(rawRefreshToken);
        var expiresAtUtc = utcNow.AddDays(_jwtOptions.RefreshTokenDays);

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokenHash,
            FamilyId = familyId ?? Guid.NewGuid().ToString("N"),
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = expiresAtUtc,
            CreatedByIp = ipAddress
        });

        await db.SaveChangesAsync(cancellationToken);

        var (accessToken, expiresIn) = tokenService.GenerateAccessToken(user, roles);
        var response = new AuthResponseDto(
            accessToken,
            "Bearer",
            expiresIn,
            new UserInfoDto(user.Id, user.Email ?? string.Empty, user.FullName, roles));

        return new AuthIssueResult(response, rawRefreshToken, expiresAtUtc);
    }

    private static Dictionary<string, string[]> MapIdentityErrors(IEnumerable<IdentityError> errors)
    {
        var passwordErrors = new List<string>();
        var emailErrors = new List<string>();

        foreach (var err in errors)
        {
            if (err.Code.Contains("Email", StringComparison.OrdinalIgnoreCase)
                || err.Code.Contains("UserName", StringComparison.OrdinalIgnoreCase))
            {
                emailErrors.Add(err.Description);
            }
            else
            {
                passwordErrors.Add(err.Description);
            }
        }

        var result = new Dictionary<string, string[]>();
        if (emailErrors.Count > 0) result["Email"] = [.. emailErrors];
        if (passwordErrors.Count > 0) result["Password"] = [.. passwordErrors];
        return result;
    }
}
