import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { createTicket, getTicketAssignees } from '../api/ticketApi';
import { useAuth } from '../auth/AuthContext';
import { TicketForm, type TicketFormValues } from '../components/TicketForm';
import type { AssigneeOption } from '../types/ticket';

export function NewTicketPage() {
  const navigate = useNavigate();
  const { isAdmin } = useAuth();
  const [assignees, setAssignees] = useState<AssigneeOption[]>([]);

  useEffect(() => {
    if (!isAdmin) return;
    const controller = new AbortController();
    getTicketAssignees(controller.signal)
      .then((list) => setAssignees(list))
      .catch(() => {
        // Non-fatal
      });
    return () => controller.abort();
  }, [isAdmin]);

  const handleSubmit = async (values: TicketFormValues) => {
    await createTicket({
      title: values.title,
      description: values.description || null,
      priority: values.priority,
      ...(isAdmin ? { assigned_to_user_id: values.assignedToUserId } : {}),
    });
    void navigate('/');
  };

  return (
    <section className="card auth-card-wide" aria-label="Create support ticket">
      <div className="section-header">
        <h2>New Support Ticket</h2>
        <p className="muted-text">Submit a new support issue or incident.</p>
      </div>
      <TicketForm
        mode="create"
        canAssign={isAdmin}
        assignees={assignees}
        submitLabel="Create Ticket"
        onSubmit={handleSubmit}
        onCancel={() => void navigate('/')}
      />
    </section>
  );
}
