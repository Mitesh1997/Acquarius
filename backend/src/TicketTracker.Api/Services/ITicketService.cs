using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;

namespace TicketTracker.Api.Services;

public sealed record TicketMutationResult(bool Found, bool AssigneeValid, TicketDto? Ticket = null);

public interface ITicketService
{
    Task<PagedResult<TicketDto>> GetTicketsAsync(TicketQueryParameters query, CancellationToken cancellationToken = default);
    Task<TicketDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<TicketMutationResult> CreateAsync(CreateTicketRequest request, string? actingUserId = null, bool canAssign = false, CancellationToken cancellationToken = default);
    Task<TicketMutationResult> UpdateAsync(int id, UpdateTicketRequest request, string? actingUserId = null, bool canAssign = false, CancellationToken cancellationToken = default);
    Task<TicketDto?> UpdateStatusAsync(int id, TicketStatus status, string? actingUserId = null, CancellationToken cancellationToken = default);
    Task<TicketMutationResult> AssignAsync(int id, string? assignedToUserId, string actingUserId, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
    Task<TicketSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AssigneeOptionDto>> GetAssigneesAsync(CancellationToken cancellationToken = default);
}
