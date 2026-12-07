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

    public async Task<TicketDto> CreateAsync(
        CreateTicketRequest request,
        string? actingUserId = null,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var ticket = new Ticket
        {
            Title = InputSanitizer.SanitizeText(request.Title),
            Description = NormalizeDescription(request.Description),
            Status = request.Status ?? TicketStatus.Open,
            Priority = request.Priority ?? TicketPriority.Medium,
            CreatedByUserId = actingUserId,
            UpdatedByUserId = actingUserId,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Tickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);

        return MapToDto(ticket);
    }

    public async Task<TicketDto?> UpdateAsync(
        int id,
        UpdateTicketRequest request,
        string? actingUserId = null,
        CancellationToken cancellationToken = default)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (ticket is null)
        {
            return null;
        }

        ticket.Title = InputSanitizer.SanitizeText(request.Title);
        ticket.Description = NormalizeDescription(request.Description);
        ticket.Status = request.Status!.Value;
        ticket.Priority = request.Priority!.Value;
        ticket.UpdatedByUserId = actingUserId;
        ticket.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(cancellationToken);

        return MapToDto(ticket);
    }

    public async Task<TicketDto?> UpdateStatusAsync(
        int id,
        TicketStatus status,
        string? actingUserId = null,
        CancellationToken cancellationToken = default)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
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

        return MapToDto(ticket);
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

    private static TicketDto MapToDto(Ticket ticket) =>
        new(
            ticket.Id,
            ticket.Title,
            ticket.Description,
            ticket.Status,
            ticket.Priority,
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
