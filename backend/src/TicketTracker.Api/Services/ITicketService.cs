using TicketTracker.Api.Domain;
using TicketTracker.Api.DTOs;

namespace TicketTracker.Api.Services;

public interface ITicketService
{
    Task<PagedResult<TicketDto>> GetTicketsAsync(TicketQueryParameters query, CancellationToken cancellationToken = default);
    Task<TicketDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<TicketDto> CreateAsync(CreateTicketRequest request, CancellationToken cancellationToken = default);
    Task<TicketDto?> UpdateAsync(int id, UpdateTicketRequest request, CancellationToken cancellationToken = default);
    Task<TicketDto?> UpdateStatusAsync(int id, TicketStatus status, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
    Task<TicketSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
}
