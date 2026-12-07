import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  createTicket,
  deleteTicket,
  getTicketSummary,
  listTickets,
  updateTicket,
  updateTicketStatus,
} from '../api/ticketApi';
import { useAuth } from '../auth/AuthContext';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { SummaryPanel } from '../components/SummaryPanel';
import { TicketFilters } from '../components/TicketFilters';
import { TicketForm, type TicketFormValues } from '../components/TicketForm';
import { TicketList } from '../components/TicketList';
import { TicketModal } from '../components/TicketModal';
import { useDebounce } from '../hooks/useDebounce';
import type {
  PagedResult,
  Ticket,
  TicketPriority,
  TicketStatus,
  TicketSummary,
} from '../types/ticket';

export function TicketBoardPage() {
  const { canManageTickets } = useAuth();

  const [statusFilter, setStatusFilter] = useState<TicketStatus | undefined>(undefined);
  const [priorityFilter, setPriorityFilter] = useState<TicketPriority | undefined>(undefined);
  const [searchInput, setSearchInput] = useState('');
  const debouncedSearch = useDebounce(searchInput, 250);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);

  const [ticketsData, setTicketsData] = useState<PagedResult<Ticket> | null>(null);
  const [ticketsLoading, setTicketsLoading] = useState(true);
  const [ticketsError, setTicketsError] = useState<string | null>(null);

  const [summary, setSummary] = useState<TicketSummary | null>(null);
  const [summaryLoading, setSummaryLoading] = useState(true);
  const [summaryError, setSummaryError] = useState<string | null>(null);

  const [actionError, setActionError] = useState<string | null>(null);
  const [updatingTicketId, setUpdatingTicketId] = useState<number | null>(null);
  const [editingTicket, setEditingTicket] = useState<Ticket | null>(null);
  const [deletingTicket, setDeletingTicket] = useState<Ticket | null>(null);
  const [deletingBusy, setDeletingBusy] = useState(false);
  const [showCreateForm, setShowCreateForm] = useState(false);
  const [refreshToken, setRefreshToken] = useState(0);

  const refreshAll = useCallback(() => {
    setRefreshToken((prev) => prev + 1);
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    setTicketsLoading(true);
    setTicketsError(null);

    listTickets(
      {
        status: statusFilter,
        priority: priorityFilter,
        search: debouncedSearch,
        page,
        pageSize,
      },
      controller.signal,
    )
      .then((result) => {
        setTicketsData(result);
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === 'AbortError') return;
        setTicketsError(err instanceof Error ? err.message : 'Failed to load tickets.');
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setTicketsLoading(false);
        }
      });

    return () => controller.abort();
  }, [statusFilter, priorityFilter, debouncedSearch, page, pageSize, refreshToken]);

  useEffect(() => {
    const controller = new AbortController();
    setSummaryLoading(true);
    setSummaryError(null);

    getTicketSummary(controller.signal)
      .then((result) => {
        setSummary(result);
      })
      .catch((err: unknown) => {
        if (err instanceof DOMException && err.name === 'AbortError') return;
        setSummaryError(err instanceof Error ? err.message : 'Failed to load summary.');
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setSummaryLoading(false);
        }
      });

    return () => controller.abort();
  }, [refreshToken]);

  const handleStatusFilterChange = (nextStatus?: TicketStatus) => {
    setStatusFilter(nextStatus);
    setPage(1);
  };

  const handlePriorityFilterChange = (nextPriority?: TicketPriority) => {
    setPriorityFilter(nextPriority);
    setPage(1);
  };

  const handleSearchChange = (nextSearch: string) => {
    setSearchInput(nextSearch);
    setPage(1);
  };

  const handleResetFilters = () => {
    setStatusFilter(undefined);
    setPriorityFilter(undefined);
    setSearchInput('');
    setPage(1);
  };

  const handleCreateTicket = async (values: TicketFormValues) => {
    setActionError(null);
    await createTicket({
      title: values.title,
      description: values.description || null,
      priority: values.priority,
    });
    setPage(1);
    refreshAll();
  };

  const handleEditTicket = async (id: number, values: TicketFormValues) => {
    setActionError(null);
    await updateTicket(id, {
      title: values.title,
      description: values.description || null,
      status: values.status,
      priority: values.priority,
    });
    setEditingTicket(null);
    refreshAll();
  };

  const handleInlineStatusChange = async (id: number, nextStatus: TicketStatus) => {
    setActionError(null);
    setUpdatingTicketId(id);
    try {
      await updateTicketStatus(id, nextStatus);
      refreshAll();
    } catch (err: unknown) {
      setActionError(
        err instanceof Error ? err.message : 'Failed to update ticket status.',
      );
    } finally {
      setUpdatingTicketId(null);
    }
  };

  const handleConfirmDelete = async () => {
    if (!deletingTicket) return;
    setActionError(null);
    setDeletingBusy(true);
    try {
      await deleteTicket(deletingTicket.id);
      setDeletingTicket(null);
      if (ticketsData && ticketsData.items.length === 1 && page > 1) {
        setPage((prev) => prev - 1);
      } else {
        refreshAll();
      }
    } catch (err: unknown) {
      setActionError(err instanceof Error ? err.message : 'Failed to delete ticket.');
    } finally {
      setDeletingBusy(false);
    }
  };

  const hasActiveFilters = Boolean(
    statusFilter || priorityFilter || debouncedSearch.trim().length > 0,
  );

  return (
    <>
      {!canManageTickets && (
        <div className="inline-alert inline-alert--info dismissible-alert" role="status">
          <span>
            Viewing in read-only mode. Sign in to create, edit, or delete tickets.
          </span>
          <Link to="/login" className="btn btn-primary btn-sm">
            Sign In
          </Link>
        </div>
      )}

      {actionError && (
        <div className="inline-alert inline-alert--error dismissible-alert" role="alert">
          <span>{actionError}</span>
          <button
            type="button"
            className="btn btn-ghost btn-sm"
            onClick={() => setActionError(null)}
            aria-label="Dismiss error"
          >
            Dismiss
          </button>
        </div>
      )}

      <SummaryPanel
        summary={summary}
        loading={summaryLoading}
        error={summaryError}
        activeStatusFilter={statusFilter}
        onSelectStatusFilter={handleStatusFilterChange}
      />

      {canManageTickets && (
        <section className="card create-section" aria-label="Create new ticket">
          <div className="section-header-row">
            <div>
              <h2>Create Support Ticket</h2>
              <p className="muted-text">Log a new customer issue or internal task.</p>
            </div>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={() => setShowCreateForm((prev) => !prev)}
              aria-expanded={showCreateForm}
            >
              {showCreateForm ? 'Collapse' : '+ Quick Create'}
            </button>
          </div>

          {showCreateForm && (
            <TicketForm
              mode="create"
              submitLabel="Create Ticket"
              onSubmit={handleCreateTicket}
            />
          )}
        </section>
      )}

      <section className="card tickets-section" aria-label="Support tickets list">
        <div className="section-header">
          <h2>Tickets</h2>
          <p className="muted-text">
            {canManageTickets
              ? 'Filter by status, search titles, or update progress inline.'
              : 'Filter by status or search titles.'}
          </p>
        </div>

        <TicketFilters
          status={statusFilter}
          priority={priorityFilter}
          search={searchInput}
          onStatusChange={handleStatusFilterChange}
          onPriorityChange={handlePriorityFilterChange}
          onSearchChange={handleSearchChange}
          onReset={handleResetFilters}
        />

        <TicketList
          data={ticketsData}
          loading={ticketsLoading}
          error={ticketsError}
          updatingTicketId={updatingTicketId}
          hasActiveFilters={hasActiveFilters}
          canManageTickets={canManageTickets}
          onRetry={refreshAll}
          onResetFilters={handleResetFilters}
          onStatusChange={(id, status) => void handleInlineStatusChange(id, status)}
          onEdit={(ticket) => setEditingTicket(ticket)}
          onRequestDelete={(ticket) => setDeletingTicket(ticket)}
          onPageChange={setPage}
          onPageSizeChange={(nextSize) => {
            setPageSize(nextSize);
            setPage(1);
          }}
        />
      </section>

      {canManageTickets && (
        <>
          <TicketModal
            ticket={editingTicket}
            onClose={() => setEditingTicket(null)}
            onSave={handleEditTicket}
          />

          <ConfirmDialog
            open={Boolean(deletingTicket)}
            title="Delete ticket"
            message={
              deletingTicket
                ? `Are you sure you want to permanently delete "#${deletingTicket.id} ${deletingTicket.title}"?`
                : ''
            }
            busy={deletingBusy}
            onConfirm={() => void handleConfirmDelete()}
            onCancel={() => setDeletingTicket(null)}
          />
        </>
      )}
    </>
  );
}
