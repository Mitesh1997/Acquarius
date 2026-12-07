using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TicketTracker.Api.Data;
using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;

namespace TicketTracker.Api.Services;

public sealed record UpdateRoleResult(bool Found, bool Succeeded, AdminUserDto? User = null, string? ErrorMessage = null);

public interface IAdminService
{
    Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(CancellationToken cancellationToken = default);
    Task<UpdateRoleResult> UpdateUserRoleAsync(string targetUserId, string role, string actingAdminUserId, CancellationToken cancellationToken = default);
    Task<int> PurgeClosedTicketsAsync(CancellationToken cancellationToken = default);
}

public sealed class AdminService(
    UserManager<ApplicationUser> userManager,
    TicketDbContext db,
    ILogger<AdminService> logger) : IAdminService
{
    public async Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        var users = await db.Users
            .AsNoTracking()
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new
            {
                u.Id,
                Email = u.Email ?? string.Empty,
                u.FullName,
                u.CreatedAt,
                u.LockoutEnd
            })
            .ToListAsync(cancellationToken);

        var userRoles = await (
            from ur in db.UserRoles.AsNoTracking()
            join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
            select new { ur.UserId, RoleName = r.Name ?? string.Empty }
        ).ToListAsync(cancellationToken);

        var roleLookup = userRoles
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.RoleName).ToList());

        return users
            .Select(u => new AdminUserDto(
                u.Id,
                u.Email,
                u.FullName,
                roleLookup.GetValueOrDefault(u.Id, []),
                u.CreatedAt,
                u.LockoutEnd))
            .ToList();
    }

    public async Task<UpdateRoleResult> UpdateUserRoleAsync(
        string targetUserId,
        string role,
        string actingAdminUserId,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(targetUserId);
        if (user is null)
        {
            return new UpdateRoleResult(Found: false, Succeeded: false);
        }

        if (string.Equals(user.Id, actingAdminUserId, StringComparison.Ordinal)
            && !string.Equals(role, AppRoles.Admin, StringComparison.Ordinal))
        {
            return new UpdateRoleResult(
                Found: true,
                Succeeded: false,
                ErrorMessage: "Administrators cannot demote their own active account.");
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        if (currentRoles.Contains(AppRoles.Admin) && !string.Equals(role, AppRoles.Admin, StringComparison.Ordinal))
        {
            var admins = await userManager.GetUsersInRoleAsync(AppRoles.Admin);
            if (admins.Count <= 1)
            {
                return new UpdateRoleResult(
                    Found: true,
                    Succeeded: false,
                    ErrorMessage: "Cannot demote the last remaining Administrator.");
            }
        }

        var removeResult = await userManager.RemoveFromRolesAsync(user, currentRoles);
        if (!removeResult.Succeeded)
        {
            return new UpdateRoleResult(Found: true, Succeeded: false, ErrorMessage: "Failed to update user role.");
        }

        var addResult = await userManager.AddToRoleAsync(user, role);
        if (!addResult.Succeeded)
        {
            return new UpdateRoleResult(Found: true, Succeeded: false, ErrorMessage: "Failed to assign target role.");
        }

        logger.LogInformation("Admin {AdminUserId} updated role for user {TargetUserId} to {Role}.",
            actingAdminUserId, targetUserId, role);

        return new UpdateRoleResult(
            Found: true,
            Succeeded: true,
            User: new AdminUserDto(
                user.Id,
                user.Email ?? string.Empty,
                user.FullName,
                [role],
                user.CreatedAt,
                user.LockoutEnd));
    }

    public async Task<int> PurgeClosedTicketsAsync(CancellationToken cancellationToken = default)
    {
        var deleted = await db.Tickets
            .Where(t => t.Status == TicketStatus.Closed)
            .ExecuteDeleteAsync(cancellationToken);

        logger.LogInformation("Purged {DeletedCount} closed tickets.", deleted);
        return deleted;
    }
}
