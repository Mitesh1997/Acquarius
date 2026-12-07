import { useEffect } from 'react';
import { TicketForm, type TicketFormValues } from './TicketForm';
import type { AssigneeOption, Ticket } from '../types/ticket';

interface TicketModalProps {
  ticket: Ticket | null;
  canAssign: boolean;
  assignees: readonly AssigneeOption[];
  onClose: () => void;
  onSave: (id: number, values: TicketFormValues) => Promise<void>;
}

export function TicketModal({
  ticket,
  canAssign,
  assignees,
  onClose,
  onSave,
}: TicketModalProps) {
  useEffect(() => {
    if (!ticket) return;

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onClose();
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [ticket, onClose]);

  if (!ticket) {
    return null;
  }

  return (
    <div
      className="modal-backdrop"
      role="dialog"
      aria-modal="true"
      aria-labelledby="edit-ticket-title"
      onClick={onClose}
    >
      <div className="modal-card" onClick={(e) => e.stopPropagation()}>
        <div className="modal-header">
          <div>
            <span className="ticket-id-tag">Ticket #{ticket.id}</span>
            <h2 id="edit-ticket-title">View &amp; Edit Ticket</h2>
          </div>
          <button
            type="button"
            className="btn btn-ghost btn-icon"
            onClick={onClose}
            aria-label="Close modal"
          >
            ✕
          </button>
        </div>

        <div className="ticket-meta-strip">
          <span>Created: {new Date(ticket.created_at).toLocaleString()}</span>
          <span>Updated: {new Date(ticket.updated_at).toLocaleString()}</span>
          <span>Assignee: {ticket.assigned_to_name ?? 'Unassigned'}</span>
        </div>

        <TicketForm
          key={ticket.id}
          mode="edit"
          canAssign={canAssign}
          assignees={assignees}
          initialValues={{
            title: ticket.title,
            description: ticket.description ?? '',
            status: ticket.status,
            priority: ticket.priority,
            assignedToUserId: ticket.assigned_to_user_id,
          }}
          submitLabel="Save Changes"
          onSubmit={(values) => onSave(ticket.id, values)}
          onCancel={onClose}
        />
      </div>
    </div>
  );
}
