import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  getAdminUsers,
  getAssigneeTicketStatusSummary,
  purgeClosedTickets,
  updateAdminUserRole,
} from '../api/ticketApi';
import { useAuth } from '../auth/AuthContext';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { RegisterPage } from './RegisterPage';
import type { AdminUser, AppRole, AssigneeTicketStatusSummary } from '../types/auth';

export function AdminPage() {
  const { user: currentUser } = useAuth();
  const [users, setUsers] = useState<AdminUser[]>([]);
  const [statusRows, setStatusRows] = useState<AssigneeTicketStatusSummary[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [updatingUserId, setUpdatingUserId] = useState<string | null>(null);
  const [confirmPurgeOpen, setConfirmPurgeOpen] = useState(false);
  const [purging, setPurging] = useState(false);

  const loadAdminData = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const [usersData, assigneeStatus] = await Promise.all([
        getAdminUsers(signal),
        getAssigneeTicketStatusSummary(signal),
      ]);
      setUsers(usersData);
      setStatusRows(assigneeStatus);
    } catch (err: unknown) {
      if (err instanceof DOMException && err.name === 'AbortError') return;
      setError(err instanceof Error ? err.message : 'Failed to load administration data.');
    } finally {
      if (!signal?.aborted) {
        setLoading(false);
      }
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void loadAdminData(controller.signal);
    return () => controller.abort();
  }, [loadAdminData]);

  const handleRoleChange = async (targetUserId: string, nextRole: AppRole) => {
    setError(null);
    setStatusMessage(null);
    setUpdatingUserId(targetUserId);
    try {
      const updated = await updateAdminUserRole(targetUserId, nextRole);
      setUsers((prev) => prev.map((u) => (u.id === targetUserId ? updated : u)));
      setStatusMessage(`Updated role for ${updated.full_name} to ${nextRole}.`);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Failed to update role.');
    } finally {
      setUpdatingUserId(null);
    }
  };

  const handlePurgeClosed = async () => {
    setError(null);
    setStatusMessage(null);
    setPurging(true);
    try {
      const result = await purgeClosedTickets();
      setConfirmPurgeOpen(false);
      setStatusMessage(`Purged ${result.deleted_count} closed ticket(s).`);
      void loadAdminData();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : 'Failed to purge closed tickets.');
    } finally {
      setPurging(false);
    }
  };

  return (
    <div className="admin-layout">
      <section className="card" aria-label="Admin maintenance operations">
        <div className="section-header-row">
          <div>
            <h2>Administration Console</h2>
            <p className="muted-text">
              Register users, manage roles, check ticket statuses per user, and purge closed tickets.
            </p>
          </div>
          <button
            type="button"
            className="btn btn-danger"
            onClick={() => setConfirmPurgeOpen(true)}
          >
            Purge Closed Tickets
          </button>
        </div>

        {statusMessage && (
          <div className="inline-alert inline-alert--success" role="status">
            {statusMessage}
          </div>
        )}

        {error && (
          <div className="inline-alert inline-alert--error" role="alert">
            {error}
          </div>
        )}
      </section>

      <section className="card" aria-label="Ticket status by assignee">
        <div className="section-header">
          <h3>Ticket Status by Assignee</h3>
          <p className="muted-text">
            Monitor Open, In Progress, and Closed tickets across every user. Click a row to inspect tickets.
          </p>
        </div>

        {loading ? (
          <div className="state-box" aria-busy="true">
            <div className="spinner" aria-hidden="true" />
            <p className="muted-text">Loading ticket status summary...</p>
          </div>
        ) : (
          <div className="table-scroll">
            <table className="ticket-table">
              <thead>
                <tr>
                  <th>Assignee</th>
                  <th>Open</th>
                  <th>In Progress</th>
                  <th>Closed</th>
                  <th>Total</th>
                  <th className="actions-col">Tickets</th>
                </tr>
              </thead>
              <tbody>
                {statusRows.map((row) => {
                  const targetFilter = row.user_id ?? 'unassigned';
                  return (
                    <tr key={targetFilter}>
                      <td>
                        <strong>{row.full_name}</strong>
                        {row.email && <p className="ticket-desc-preview">{row.email}</p>}
                      </td>
                      <td>
                        <span className="badge badge--status-open">{row.open}</span>
                      </td>
                      <td>
                        <span className="badge badge--status-in_progress">{row.in_progress}</span>
                      </td>
                      <td>
                        <span className="badge badge--status-closed">{row.closed}</span>
                      </td>
                      <td>
                        <strong>{row.total}</strong>
                      </td>
                      <td className="actions-col">
                        <Link
                          to={`/?assignee=${encodeURIComponent(targetFilter)}`}
                          className="btn btn-ghost btn-sm"
                        >
                          View Tickets
                        </Link>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <RegisterPage
        embedded
        onUserCreated={(created) => {
          setUsers((prev) => [created, ...prev]);
          void getAssigneeTicketStatusSummary()
            .then((rows) => setStatusRows(rows))
            .catch(() => {
              // Non-fatal refresh
            });
        }}
      />

      <section className="card" aria-label="User role management">
        <div className="section-header">
          <h3>Registered Users</h3>
          <p className="muted-text">Promote or demote Agent and Admin permissions.</p>
        </div>

        {loading ? (
          <div className="state-box" aria-busy="true">
            <div className="spinner" aria-hidden="true" />
            <p className="muted-text">Loading users...</p>
          </div>
        ) : (
          <div className="table-scroll">
            <table className="ticket-table">
              <thead>
                <tr>
                  <th>Name</th>
                  <th>Email</th>
                  <th>Role</th>
                  <th>Created</th>
                </tr>
              </thead>
              <tbody>
                {users.map((u) => {
                  const primaryRole: AppRole = u.roles.includes('Admin') ? 'Admin' : 'Agent';
                  const isSelf = currentUser?.id === u.id;
                  return (
                    <tr key={u.id}>
                      <td>
                        <strong>{u.full_name}</strong>
                        {isSelf && <span className="self-tag"> (You)</span>}
                      </td>
                      <td>{u.email}</td>
                      <td>
                        <select
                          aria-label={`Role for ${u.email}`}
                          value={primaryRole}
                          disabled={updatingUserId === u.id || isSelf}
                          onChange={(e) =>
                            void handleRoleChange(u.id, e.target.value as AppRole)
                          }
                          className="filter-select"
                        >
                          <option value="Agent">Agent</option>
                          <option value="Admin">Admin</option>
                        </select>
                      </td>
                      <td className="date-cell">
                        {new Date(u.created_at).toLocaleDateString()}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <ConfirmDialog
        open={confirmPurgeOpen}
        title="Purge closed tickets"
        message="This will permanently delete all tickets with status 'closed'. Continue?"
        confirmLabel="Purge All Closed"
        busy={purging}
        onConfirm={() => void handlePurgeClosed()}
        onCancel={() => setConfirmPurgeOpen(false)}
      />
    </div>
  );
}
