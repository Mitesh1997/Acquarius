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
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
public sealed class AdminController(IAdminService adminService) : ControllerBase
{
    [HttpGet("users")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdminUserDto>>> GetUsers(CancellationToken cancellationToken)
    {
        var users = await adminService.GetUsersAsync(cancellationToken);
        return Ok(users);
    }

    [HttpPut("users/{userId}/role")]
    [EnableRateLimiting("write")]
    [ProducesResponseType(typeof(AdminUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AdminUserDto>> UpdateUserRole(
        string userId,
        [FromBody] UpdateUserRoleRequest request,
        CancellationToken cancellationToken)
    {
        var actingAdminId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var result = await adminService.UpdateUserRoleAsync(userId, request.Role, actingAdminId, cancellationToken);

        if (!result.Found)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "User not found.",
                Detail = $"User '{userId}' was not found.",
                Instance = HttpContext.Request.Path
            });
        }

        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(request.Role), result.ErrorMessage ?? "Role update rejected.");
            return ValidationProblem(ModelState);
        }

        return Ok(result.User);
    }

    [HttpDelete("tickets/closed")]
    [EnableRateLimiting("write")]
    [ProducesResponseType(typeof(PurgeClosedTicketsResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PurgeClosedTicketsResultDto>> PurgeClosedTickets(CancellationToken cancellationToken)
    {
        var deletedCount = await adminService.PurgeClosedTicketsAsync(cancellationToken);
        return Ok(new PurgeClosedTicketsResultDto(deletedCount));
    }

    [HttpGet("tickets/status-by-assignee")]
    [ProducesResponseType(typeof(IReadOnlyList<AssigneeTicketStatusSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AssigneeTicketStatusSummaryDto>>> GetTicketStatusByAssignee(
        CancellationToken cancellationToken)
    {
        var summary = await adminService.GetTicketStatusByAssigneeAsync(cancellationToken);
        return Ok(summary);
    }
}
