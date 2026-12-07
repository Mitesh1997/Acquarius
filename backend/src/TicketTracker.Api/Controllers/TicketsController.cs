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
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Agent}")]
[Produces("application/json")]
public sealed class TicketsController(ITicketService ticketService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<TicketDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResult<TicketDto>>> GetTickets(
        [FromQuery] TicketQueryParameters query,
        CancellationToken cancellationToken)
    {
        var result = await ticketService.GetTicketsAsync(query, cancellationToken);
        return Ok(result);
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(TicketSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TicketSummaryDto>> GetSummary(CancellationToken cancellationToken)
    {
        var summary = await ticketService.GetSummaryAsync(cancellationToken);
        return Ok(summary);
    }

    [HttpGet("assignees")]
    [ProducesResponseType(typeof(IReadOnlyList<AssigneeOptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<AssigneeOptionDto>>> GetAssignees(CancellationToken cancellationToken)
    {
        var assignees = await ticketService.GetAssigneesAsync(cancellationToken);
        return Ok(assignees);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(TicketDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDto>> GetById(int id, CancellationToken cancellationToken)
    {
        var ticket = await ticketService.GetByIdAsync(id, cancellationToken);
        if (ticket is null)
        {
            return TicketNotFound(id);
        }

        return Ok(ticket);
    }

    [HttpPost]
    [EnableRateLimiting("write")]
    [ProducesResponseType(typeof(TicketDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TicketDto>> Create(
        [FromBody] CreateTicketRequest request,
        CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole(AppRoles.Admin);
        if (!isAdmin && !string.IsNullOrWhiteSpace(request.AssignedToUserId))
        {
            return Forbid();
        }

        var actingUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await ticketService.CreateAsync(request, actingUserId, canAssign: isAdmin, cancellationToken);
        if (!result.AssigneeValid)
        {
            ModelState.AddModelError(nameof(request.AssignedToUserId), "Selected assignee user does not exist.");
            return ValidationProblem(ModelState);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Ticket!.Id }, result.Ticket);
    }

    [HttpPut("{id:int}")]
    [EnableRateLimiting("write")]
    [ProducesResponseType(typeof(TicketDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDto>> Update(
        int id,
        [FromBody] UpdateTicketRequest request,
        CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole(AppRoles.Admin);
        if (!isAdmin && !string.IsNullOrWhiteSpace(request.AssignedToUserId))
        {
            return Forbid();
        }

        var actingUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await ticketService.UpdateAsync(id, request, actingUserId, canAssign: isAdmin, cancellationToken);
        if (!result.Found)
        {
            return TicketNotFound(id);
        }

        if (!result.AssigneeValid)
        {
            ModelState.AddModelError(nameof(request.AssignedToUserId), "Selected assignee user does not exist.");
            return ValidationProblem(ModelState);
        }

        return Ok(result.Ticket);
    }

    [HttpPatch("{id:int}/status")]
    [EnableRateLimiting("write")]
    [ProducesResponseType(typeof(TicketDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDto>> UpdateStatus(
        int id,
        [FromBody] UpdateTicketStatusRequest request,
        CancellationToken cancellationToken)
    {
        var actingUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var updated = await ticketService.UpdateStatusAsync(id, request.Status!.Value, actingUserId, cancellationToken);
        if (updated is null)
        {
            return TicketNotFound(id);
        }

        return Ok(updated);
    }

    [HttpPatch("{id:int}/assign")]
    [Authorize(Roles = AppRoles.Admin)]
    [EnableRateLimiting("write")]
    [ProducesResponseType(typeof(TicketDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDto>> Assign(
        int id,
        [FromBody] AssignTicketRequest request,
        CancellationToken cancellationToken)
    {
        var actingAdminId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var result = await ticketService.AssignAsync(id, request.AssignedToUserId, actingAdminId, cancellationToken);
        if (!result.Found)
        {
            return TicketNotFound(id);
        }

        if (!result.AssigneeValid)
        {
            ModelState.AddModelError(nameof(request.AssignedToUserId), "Selected assignee user does not exist.");
            return ValidationProblem(ModelState);
        }

        return Ok(result.Ticket);
    }

    [HttpDelete("{id:int}")]
    [EnableRateLimiting("write")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var deleted = await ticketService.DeleteAsync(id, cancellationToken);
        if (!deleted)
        {
            return TicketNotFound(id);
        }

        return NoContent();
    }

    private NotFoundObjectResult TicketNotFound(int id) =>
        NotFound(new ProblemDetails
        {
            Status = StatusCodes.Status404NotFound,
            Title = "Ticket not found.",
            Detail = $"Ticket with id {id} was not found.",
            Instance = HttpContext.Request.Path
        });
}
