import {
  PRIORITY_LABELS,
  STATUS_LABELS,
  TICKET_PRIORITIES,
  TICKET_STATUSES,
  type TicketPriority,
  type TicketStatus,
  type TicketSummary,
} from '../types/ticket';

interface SummaryPanelProps {
  summary: TicketSummary | null;
  loading: boolean;
  error: string | null;
  activeStatusFilter?: TicketStatus;
  onSelectStatusFilter: (status?: TicketStatus) => void;
}

const STATUS_ACCENT: Record<TicketStatus, string> = {
  open: 'var(--status-open)',
  in_progress: 'var(--status-progress)',
  closed: 'var(--status-closed)',
};

const PRIORITY_ACCENT: Record<TicketPriority, string> = {
  low: 'var(--priority-low)',
  medium: 'var(--priority-medium)',
  high: 'var(--priority-high)',
};

export function SummaryPanel({
  summary,
  loading,
  error,
  activeStatusFilter,
  onSelectStatusFilter,
}: SummaryPanelProps) {
  if (error) {
    return (
      <section className="card summary-section" aria-label="Ticket summary">
        <div className="inline-alert inline-alert--error" role="alert">
          Unable to load summary metrics: {error}
        </div>
      </section>
    );
  }

  if (loading && !summary) {
    return (
      <section className="card summary-section" aria-label="Ticket summary" aria-busy="true">
        <div className="summary-skeleton">
          <div className="skeleton-box" />
          <div className="skeleton-box" />
          <div className="skeleton-box" />
          <div className="skeleton-box" />
        </div>
      </section>
    );
  }

  if (!summary) {
    return null;
  }

  const total = summary.total;

  return (
    <section className="summary-section" aria-label="Ticket summary">
      <div className="summary-kpis">
        <button
          type="button"
          className={`kpi-card ${!activeStatusFilter ? 'kpi-card--active' : ''}`}
          onClick={() => onSelectStatusFilter(undefined)}
        >
          <span className="kpi-label">Total Tickets</span>
          <strong className="kpi-value">{total}</strong>
          <span className="kpi-hint">Show all</span>
        </button>

        {TICKET_STATUSES.map((status) => {
          const count = summary.by_status[status];
          const isActive = activeStatusFilter === status;
          const pct = total > 0 ? Math.round((count / total) * 100) : 0;

          return (
            <button
              key={status}
              type="button"
              className={`kpi-card ${isActive ? 'kpi-card--active' : ''}`}
              onClick={() => onSelectStatusFilter(isActive ? undefined : status)}
            >
              <span className="kpi-label">
                <span className="dot" style={{ backgroundColor: STATUS_ACCENT[status] }} />
                {STATUS_LABELS[status]}
              </span>
              <strong className="kpi-value">{count}</strong>
              <span className="kpi-hint">{pct}% of total</span>
            </button>
          );
        })}
      </div>

      <div className="card summary-charts">
        <div className="chart-block">
          <div className="chart-header">
            <h3>By Status</h3>
            <span className="muted-text">{total} total</span>
          </div>
          <div className="stacked-bar" role="img" aria-label="Ticket distribution by status">
            {total === 0 ? (
              <div className="stacked-bar-empty" />
            ) : (
              TICKET_STATUSES.map((status) => {
                const count = summary.by_status[status];
                if (count === 0) return null;
                const widthPct = (count / total) * 100;
                return (
                  <div
                    key={status}
                    className="stacked-bar-segment"
                    style={{ width: `${widthPct}%`, backgroundColor: STATUS_ACCENT[status] }}
                    title={`${STATUS_LABELS[status]}: ${count}`}
                  />
                );
              })
            )}
          </div>
          <div className="legend-row">
            {TICKET_STATUSES.map((status) => (
              <span key={status} className="legend-item">
                <span className="dot" style={{ backgroundColor: STATUS_ACCENT[status] }} />
                {STATUS_LABELS[status]} ({summary.by_status[status]})
              </span>
            ))}
          </div>
        </div>

        <div className="chart-block">
          <div className="chart-header">
            <h3>By Priority</h3>
            <span className="muted-text">Workload split</span>
          </div>
          <div className="priority-bars">
            {TICKET_PRIORITIES.map((priority) => {
              const count = summary.by_priority[priority];
              const widthPct = total > 0 ? (count / total) * 100 : 0;
              return (
                <div key={priority} className="priority-bar-row">
                  <span className="priority-bar-label">{PRIORITY_LABELS[priority]}</span>
                  <div className="priority-bar-track">
                    <div
                      className="priority-bar-fill"
                      style={{
                        width: `${widthPct}%`,
                        backgroundColor: PRIORITY_ACCENT[priority],
                      }}
                    />
                  </div>
                  <span className="priority-bar-count">{count}</span>
                </div>
              );
            })}
          </div>
        </div>
      </div>
    </section>
  );
}
