import { Link } from 'react-router-dom';

export function UnauthorizedPage() {
  return (
    <section className="card state-box" aria-label="Access denied">
      <h2 className="state-title">Access Denied (403)</h2>
      <p className="muted-text">
        Your account does not have permission to access this administrative area.
      </p>
      <Link to="/" className="btn btn-primary">
        Return to Ticket Board
      </Link>
    </section>
  );
}
