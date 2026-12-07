import { useNavigate } from 'react-router-dom';
import { createTicket } from '../api/ticketApi';
import { TicketForm, type TicketFormValues } from '../components/TicketForm';

export function NewTicketPage() {
  const navigate = useNavigate();

  const handleSubmit = async (values: TicketFormValues) => {
    await createTicket({
      title: values.title,
      description: values.description || null,
      priority: values.priority,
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
        submitLabel="Create Ticket"
        onSubmit={handleSubmit}
        onCancel={() => void navigate('/')}
      />
    </section>
  );
}
