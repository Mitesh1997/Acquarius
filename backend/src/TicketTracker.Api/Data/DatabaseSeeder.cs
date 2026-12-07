using Microsoft.AspNetCore.Identity;
using TicketTracker.Api.Domain;

namespace TicketTracker.Api.Data;

public static class DatabaseSeeder
{
    public static async Task SeedRolesAndAdminAsync(
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var roleName in AppRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(roleName));
                if (!result.Succeeded)
                {
                    logger.LogWarning("Failed to seed role {Role}: {Errors}",
                        roleName,
                        string.Join(", ", result.Errors.Select(e => e.Code)));
                }
            }
        }

        // Bootstrap Admin only when explicitly supplied via environment variables / User Secrets.
        var adminEmail = configuration["SeedAdmin:Email"]?.Trim();
        var adminPassword = configuration["SeedAdmin:Password"];
        var adminFullName = configuration["SeedAdmin:FullName"]?.Trim();

        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            return;
        }

        var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existingAdmin = await userManager.FindByEmailAsync(adminEmail);
        if (existingAdmin is not null)
        {
            if (!await userManager.IsInRoleAsync(existingAdmin, AppRoles.Admin))
            {
                await userManager.AddToRoleAsync(existingAdmin, AppRoles.Admin);
            }
            return;
        }

        var timeProvider = serviceProvider.GetRequiredService<TimeProvider>();
        var adminUser = new ApplicationUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            FullName = string.IsNullOrWhiteSpace(adminFullName) ? "System Administrator" : adminFullName,
            EmailConfirmed = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };

        var createResult = await userManager.CreateAsync(adminUser, adminPassword);
        if (createResult.Succeeded)
        {
            await userManager.AddToRoleAsync(adminUser, AppRoles.Admin);
            logger.LogInformation("Bootstrapped initial Admin account {UserId}.", adminUser.Id);
        }
        else
        {
            logger.LogWarning("Failed to bootstrap Admin account: {Errors}",
                string.Join(", ", createResult.Errors.Select(e => e.Code)));
        }
    }
}
