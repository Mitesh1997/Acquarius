import {
  PRIORITY_LABELS,
  STATUS_LABELS,
  TICKET_STATUSES,
  type PagedResult,
  type Ticket,
  type TicketStatus,
} from '../types/ticket';

interface TicketListProps {
  data: PagedResult<Ticket> | null;
  loading: boolean;
  error: string | null;
  updatingTicketId: number | null;
  hasActiveFilters: boolean;
  canManageTickets: boolean;
  onRetry: () => void;
  onResetFilters: () => void;
  onStatusChange: (ticketId: number, status: TicketStatus) => void;
  onEdit: (ticket: Ticket) => void;
  onRequestDelete: (ticket: Ticket) => void;
  onPageChange: (page: number) => void;
  onPageSizeChange: (pageSize: number) => void;
}

function formatDate(iso: string): string {
  return new Date(iso).toLocaleDateString(undefined, {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
  });
}

export function TicketList({
  data,
  loading,
  error,
  updatingTicketId,
  hasActiveFilters,
  canManageTickets,
  onRetry,
  onResetFilters,
  onStatusChange,
  onEdit,
  onRequestDelete,
  onPageChange,
  onPageSizeChange,
}: TicketListProps) {
  if (error) {
    return (
      <div className="state-box" role="alert">
        <p className="state-title">Could not load tickets</p>
        <p className="muted-text">{error}</p>
        <button type="button" className="btn btn-primary" onClick={onRetry}>
          Try Again
        </button>
      </div>
    );
  }

  if (loading && !data) {
    return (
      <div className="state-box" aria-busy="true" aria-live="polite">
        <div className="spinner" aria-hidden="true" />
        <p className="muted-text">Loading tickets...</p>
      </div>
    );
  }

  if (!data || data.items.length === 0) {
    return (
      <div className="state-box">
        <p className="state-title">
          {hasActiveFilters ? 'No tickets match your filters' : 'No support tickets yet'}
        </p>
        <p className="muted-text">
          {hasActiveFilters
            ? 'Try adjusting your search term or status filter.'
            : canManageTickets
              ? 'Create your first support ticket using the form above.'
              : 'Sign in to create or manage support tickets.'}
        </p>
        {hasActiveFilters && (
          <button type="button" className="btn btn-secondary" onClick={onResetFilters}>
            Reset Filters
          </button>
        )}
      </div>
    );
  }

  const { items, page, page_size: pageSize, total_count: totalCount, total_pages: totalPages } = data;
  const startItem = (page - 1) * pageSize + 1;
  const endItem = Math.min(page * pageSize, totalCount);

  return (
    <div className={`ticket-list-wrap ${loading ? 'ticket-list-wrap--refreshing' : ''}`}>
      {/* Desktop Table */}
      <div className="table-scroll">
        <table className="ticket-table">
          <thead>
            <tr>
              <th>ID</th>
              <th>Ticket</th>
              <th>Priority</th>
              <th>Status</th>
              <th>Created</th>
              {canManageTickets && <th className="actions-col">Actions</th>}
            </tr>
          </thead>
          <tbody>
            {items.map((ticket) => {
              const isUpdating = updatingTicketId === ticket.id;
              return (
                <tr key={ticket.id}>
                  <td className="mono-cell">#{ticket.id}</td>
                  <td>
                    {canManageTickets ? (
                      <button
                        type="button"
                        className="ticket-title-btn"
                        onClick={() => onEdit(ticket)}
                      >
                        {ticket.title}
                      </button>
                    ) : (
                      <span className="ticket-title-text">{ticket.title}</span>
                    )}
                    {ticket.description && (
                      <p className="ticket-desc-preview">{ticket.description}</p>
                    )}
                  </td>
                  <td>
                    <span className={`badge badge--priority-${ticket.priority}`}>
                      {PRIORITY_LABELS[ticket.priority]}
                    </span>
                  </td>
                  <td>
                    {canManageTickets ? (
                      <select
                        aria-label={`Status for ticket ${ticket.id}`}
                        className={`status-select status-select--${ticket.status}`}
                        value={ticket.status}
                        disabled={isUpdating}
                        onChange={(e) =>
                          onStatusChange(ticket.id, e.target.value as TicketStatus)
                        }
                      >
                        {TICKET_STATUSES.map((status) => (
                          <option key={status} value={status}>
                            {STATUS_LABELS[status]}
                          </option>
                        ))}
                      </select>
                    ) : (
                      <span className={`badge badge--status-${ticket.status}`}>
                        {STATUS_LABELS[ticket.status]}
                      </span>
                    )}
                  </td>
                  <td className="date-cell">{formatDate(ticket.created_at)}</td>
                  {canManageTickets && (
                    <td className="actions-col">
                      <div className="row-actions">
                        <button
                          type="button"
                          className="btn btn-ghost btn-sm"
                          onClick={() => onEdit(ticket)}
                        >
                          Edit
                        </button>
                        <button
                          type="button"
                          className="btn btn-danger-ghost btn-sm"
                          onClick={() => onRequestDelete(ticket)}
                        >
                          Delete
                        </button>
                      </div>
                    </td>
                  )}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>

      {/* Mobile Cards */}
      <div className="mobile-ticket-cards">
        {items.map((ticket) => {
          const isUpdating = updatingTicketId === ticket.id;
          return (
            <article key={ticket.id} className="mobile-ticket-card">
              <div className="mobile-card-top">
                <span className="mono-cell">#{ticket.id}</span>
                <span className={`badge badge--priority-${ticket.priority}`}>
                  {PRIORITY_LABELS[ticket.priority]}
                </span>
              </div>

              {canManageTickets ? (
                <button
                  type="button"
                  className="ticket-title-btn"
                  onClick={() => onEdit(ticket)}
                >
                  {ticket.title}
                </button>
              ) : (
                <span className="ticket-title-text">{ticket.title}</span>
              )}

              {ticket.description && (
                <p className="ticket-desc-preview">{ticket.description}</p>
              )}

              <div className="mobile-card-controls">
                {canManageTickets ? (
                  <select
                    aria-label={`Mobile status for ticket ${ticket.id}`}
                    className={`status-select status-select--${ticket.status}`}
                    value={ticket.status}
                    disabled={isUpdating}
                    onChange={(e) =>
                      onStatusChange(ticket.id, e.target.value as TicketStatus)
                    }
                  >
                    {TICKET_STATUSES.map((status) => (
                      <option key={status} value={status}>
                        {STATUS_LABELS[status]}
                      </option>
                    ))}
                  </select>
                ) : (
                  <span className={`badge badge--status-${ticket.status}`}>
                    {STATUS_LABELS[ticket.status]}
                  </span>
                )}

                {canManageTickets && (
                  <div className="row-actions">
                    <button
                      type="button"
                      className="btn btn-ghost btn-sm"
                      onClick={() => onEdit(ticket)}
                    >
                      Edit
                    </button>
                    <button
                      type="button"
                      className="btn btn-danger-ghost btn-sm"
                      onClick={() => onRequestDelete(ticket)}
                    >
                      Delete
                    </button>
                  </div>
                )}
              </div>
              <span className="date-cell">Created {formatDate(ticket.created_at)}</span>
            </article>
          );
        })}
      </div>

      {/* Pagination */}
      <div className="pagination-bar">
        <span className="muted-text">
          Showing {startItem}–{endItem} of {totalCount} tickets
        </span>

        <div className="pagination-controls">
          <label className="page-size-label">
            <span>Rows</span>
            <select
              value={pageSize}
              onChange={(e) => onPageSizeChange(Number(e.target.value))}
              aria-label="Rows per page"
            >
              <option value={5}>5</option>
              <option value={10}>10</option>
              <option value={20}>20</option>
            </select>
          </label>

          <button
            type="button"
            className="btn btn-secondary btn-sm"
            disabled={page <= 1}
            onClick={() => onPageChange(page - 1)}
          >
            Previous
          </button>
          <span className="page-indicator">
            Page {page} of {Math.max(1, totalPages)}
          </span>
          <button
            type="button"
            className="btn btn-secondary btn-sm"
            disabled={page >= totalPages}
            onClick={() => onPageChange(page + 1)}
          >
            Next
          </button>
        </div>
      </div>
    </div>
  );
}
