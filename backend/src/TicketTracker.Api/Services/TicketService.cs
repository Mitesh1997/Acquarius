using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TicketTracker.Api.Data;
using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;
using TicketTracker.Api.Security;

namespace TicketTracker.Api.Services;

public sealed class TicketService(TicketDbContext db, TimeProvider timeProvider) : ITicketService
{
    private static readonly Expression<Func<Ticket, TicketDto>> ProjectToDto =
        t => new TicketDto(
            t.Id,
            t.Title,
            t.Description,
            t.Status,
            t.Priority,
            t.AssignedToUserId,
            t.AssignedToUser != null ? t.AssignedToUser.FullName : null,
            t.CreatedByUserId,
            t.UpdatedByUserId,
            t.CreatedAt,
            t.UpdatedAt);

    public async Task<PagedResult<TicketDto>> GetTicketsAsync(
        TicketQueryParameters query,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Ticket> ticketsQuery = db.Tickets.AsNoTracking();

        if (query.Status.HasValue)
        {
            ticketsQuery = ticketsQuery.Where(t => t.Status == query.Status.Value);
        }

        if (query.Priority.HasValue)
        {
            ticketsQuery = ticketsQuery.Where(t => t.Priority == query.Priority.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.AssignedToUserId))
        {
            var trimmedAssignee = query.AssignedToUserId.Trim();
            ticketsQuery = string.Equals(trimmedAssignee, "unassigned", StringComparison.OrdinalIgnoreCase)
                ? ticketsQuery.Where(t => t.AssignedToUserId == null)
                : ticketsQuery.Where(t => t.AssignedToUserId == trimmedAssignee);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var sanitizedSearch = InputSanitizer.SanitizeText(query.Search);
            if (sanitizedSearch.Length > 0)
            {
                var escapedSearch = EscapeLikePattern(sanitizedSearch);
                var pattern = $"%{escapedSearch}%";
                ticketsQuery = ticketsQuery.Where(t => EF.Functions.Like(t.Title, pattern, "\\"));
            }
        }

        var totalCount = await ticketsQuery.CountAsync(cancellationToken);
        var totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)query.PageSize);

        var items = await ticketsQuery
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ProjectToDto)
            .ToListAsync(cancellationToken);

        return new PagedResult<TicketDto>(
            items,
            query.Page,
            query.PageSize,
            totalCount,
            totalPages);
    }

    public async Task<TicketDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await db.Tickets
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(ProjectToDto)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<TicketMutationResult> CreateAsync(
        CreateTicketRequest request,
        string? actingUserId = null,
        bool canAssign = false,
        CancellationToken cancellationToken = default)
    {
        string? resolvedAssigneeId = null;
        string? assigneeName = null;

        if (canAssign && !string.IsNullOrWhiteSpace(request.AssignedToUserId))
        {
            var assignee = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == request.AssignedToUserId.Trim())
                .Select(u => new { u.Id, u.FullName })
                .FirstOrDefaultAsync(cancellationToken);

            if (assignee is null)
            {
                return new TicketMutationResult(Found: true, AssigneeValid: false);
            }

            resolvedAssigneeId = assignee.Id;
            assigneeName = assignee.FullName;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var ticket = new Ticket
        {
            Title = InputSanitizer.SanitizeText(request.Title),
            Description = NormalizeDescription(request.Description),
            Status = request.Status ?? TicketStatus.Open,
            Priority = request.Priority ?? TicketPriority.Medium,
            AssignedToUserId = resolvedAssigneeId,
            CreatedByUserId = actingUserId,
            UpdatedByUserId = actingUserId,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Tickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);

        return new TicketMutationResult(Found: true, AssigneeValid: true, Ticket: MapToDto(ticket, assigneeName));
    }

    public async Task<TicketMutationResult> UpdateAsync(
        int id,
        UpdateTicketRequest request,
        string? actingUserId = null,
        bool canAssign = false,
        CancellationToken cancellationToken = default)
    {
        var ticket = await db.Tickets
            .Include(t => t.AssignedToUser)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (ticket is null)
        {
            return new TicketMutationResult(Found: false, AssigneeValid: true);
        }

        string? assigneeName = ticket.AssignedToUser?.FullName;
        if (canAssign)
        {
            if (string.IsNullOrWhiteSpace(request.AssignedToUserId))
            {
                ticket.AssignedToUserId = null;
                assigneeName = null;
            }
            else
            {
                var targetId = request.AssignedToUserId.Trim();
                var assignee = await db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == targetId)
                    .Select(u => new { u.Id, u.FullName })
                    .FirstOrDefaultAsync(cancellationToken);

                if (assignee is null)
                {
                    return new TicketMutationResult(Found: true, AssigneeValid: false);
                }

                ticket.AssignedToUserId = assignee.Id;
                assigneeName = assignee.FullName;
            }
        }

        ticket.Title = InputSanitizer.SanitizeText(request.Title);
        ticket.Description = NormalizeDescription(request.Description);
        ticket.Status = request.Status!.Value;
        ticket.Priority = request.Priority!.Value;
        ticket.UpdatedByUserId = actingUserId;
        ticket.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(cancellationToken);

        return new TicketMutationResult(Found: true, AssigneeValid: true, Ticket: MapToDto(ticket, assigneeName));
    }

    public async Task<TicketDto?> UpdateStatusAsync(
        int id,
        TicketStatus status,
        string? actingUserId = null,
        CancellationToken cancellationToken = default)
    {
        var ticket = await db.Tickets
            .Include(t => t.AssignedToUser)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
        {
            return null;
        }

        if (ticket.Status != status)
        {
            ticket.Status = status;
            ticket.UpdatedByUserId = actingUserId;
            ticket.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(cancellationToken);
        }

        return MapToDto(ticket, ticket.AssignedToUser?.FullName);
    }

    public async Task<TicketMutationResult> AssignAsync(
        int id,
        string? assignedToUserId,
        string actingUserId,
        CancellationToken cancellationToken = default)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
        {
            return new TicketMutationResult(Found: false, AssigneeValid: true);
        }

        string? assigneeName = null;
        if (string.IsNullOrWhiteSpace(assignedToUserId))
        {
            ticket.AssignedToUserId = null;
        }
        else
        {
            var targetId = assignedToUserId.Trim();
            var assignee = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == targetId)
                .Select(u => new { u.Id, u.FullName })
                .FirstOrDefaultAsync(cancellationToken);

            if (assignee is null)
            {
                return new TicketMutationResult(Found: true, AssigneeValid: false);
            }

            ticket.AssignedToUserId = assignee.Id;
            assigneeName = assignee.FullName;
        }

        ticket.UpdatedByUserId = actingUserId;
        ticket.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        return new TicketMutationResult(Found: true, AssigneeValid: true, Ticket: MapToDto(ticket, assigneeName));
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
        {
            return false;
        }

        db.Tickets.Remove(ticket);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<TicketSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        // Aggregate counts directly in SQL via GROUP BY rather than loading ticket rows into memory.
        var statusRows = await db.Tickets
            .AsNoTracking()
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var priorityRows = await db.Tickets
            .AsNoTracking()
            .GroupBy(t => t.Priority)
            .Select(g => new { Priority = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var statusLookup = statusRows.ToDictionary(x => x.Status, x => x.Count);
        var priorityLookup = priorityRows.ToDictionary(x => x.Priority, x => x.Count);

        var open = statusLookup.GetValueOrDefault(TicketStatus.Open);
        var inProgress = statusLookup.GetValueOrDefault(TicketStatus.InProgress);
        var closed = statusLookup.GetValueOrDefault(TicketStatus.Closed);

        return new TicketSummaryDto(
            Total: open + inProgress + closed,
            ByStatus: new TicketStatusCountsDto(open, inProgress, closed),
            ByPriority: new TicketPriorityCountsDto(
                Low: priorityLookup.GetValueOrDefault(TicketPriority.Low),
                Medium: priorityLookup.GetValueOrDefault(TicketPriority.Medium),
                High: priorityLookup.GetValueOrDefault(TicketPriority.High)));
    }

    public async Task<IReadOnlyList<AssigneeOptionDto>> GetAssigneesAsync(CancellationToken cancellationToken = default)
    {
        var users = await db.Users
            .AsNoTracking()
            .OrderBy(u => u.FullName)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                Email = u.Email ?? string.Empty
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
            .Select(u => new AssigneeOptionDto(
                u.Id,
                u.FullName,
                u.Email,
                roleLookup.GetValueOrDefault(u.Id, [])))
            .ToList();
    }

    private static TicketDto MapToDto(Ticket ticket, string? assignedToName) =>
        new(
            ticket.Id,
            ticket.Title,
            ticket.Description,
            ticket.Status,
            ticket.Priority,
            ticket.AssignedToUserId,
            assignedToName,
            ticket.CreatedByUserId,
            ticket.UpdatedByUserId,
            ticket.CreatedAt,
            ticket.UpdatedAt);

    private static string? NormalizeDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var sanitized = InputSanitizer.SanitizeText(description, allowNewlines: true);
        return sanitized.Length == 0 ? null : sanitized;
    }

    private static string EscapeLikePattern(string input) =>
        input
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal);
}
