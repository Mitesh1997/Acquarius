import {
  PRIORITY_LABELS,
  STATUS_LABELS,
  TICKET_PRIORITIES,
  TICKET_STATUSES,
  type TicketPriority,
  type TicketStatus,
} from '../types/ticket';

interface TicketFiltersProps {
  status?: TicketStatus;
  priority?: TicketPriority;
  search: string;
  onStatusChange: (status?: TicketStatus) => void;
  onPriorityChange: (priority?: TicketPriority) => void;
  onSearchChange: (search: string) => void;
  onReset: () => void;
}

export function TicketFilters({
  status,
  priority,
  search,
  onStatusChange,
  onPriorityChange,
  onSearchChange,
  onReset,
}: TicketFiltersProps) {
  const hasActiveFilters = Boolean(status || priority || search.trim().length > 0);

  return (
    <div className="filters-bar" role="search" aria-label="Filter tickets">
      <div className="status-pills" role="group" aria-label="Filter by status">
        <button
          type="button"
          className={`pill ${!status ? 'pill--active' : ''}`}
          onClick={() => onStatusChange(undefined)}
        >
          All
        </button>
        {TICKET_STATUSES.map((item) => (
          <button
            key={item}
            type="button"
            className={`pill ${status === item ? 'pill--active' : ''}`}
            onClick={() => onStatusChange(item)}
          >
            {STATUS_LABELS[item]}
          </button>
        ))}
      </div>

      <div className="filters-inputs">
        <div className="search-input-wrap">
          <label htmlFor="ticket-search" className="sr-only">
            Search tickets by title
          </label>
          <input
            id="ticket-search"
            type="search"
            value={search}
            onChange={(e) => onSearchChange(e.target.value)}
            placeholder="Search by title..."
            className="search-input"
          />
        </div>

        <div>
          <label htmlFor="ticket-priority-filter" className="sr-only">
            Filter by priority
          </label>
          <select
            id="ticket-priority-filter"
            value={priority ?? ''}
            onChange={(e) =>
              onPriorityChange(e.target.value ? (e.target.value as TicketPriority) : undefined)
            }
            className="filter-select"
            aria-label="Filter by priority"
          >
            <option value="">All Priorities</option>
            {TICKET_PRIORITIES.map((item) => (
              <option key={item} value={item}>
                {PRIORITY_LABELS[item]}
              </option>
            ))}
          </select>
        </div>

        {hasActiveFilters && (
          <button type="button" className="btn btn-ghost" onClick={onReset}>
            Clear filters
          </button>
        )}
      </div>
    </div>
  );
}
