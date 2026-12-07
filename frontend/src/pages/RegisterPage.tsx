import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ApiError, registerUserByAdmin } from '../api/ticketApi';
import type { AdminUser, AppRole } from '../types/auth';

function validatePassword(password: string): string | null {
  if (password.length < 8) return 'Password must be at least 8 characters.';
  if (!/[A-Z]/.test(password)) return 'Password must include an uppercase letter.';
  if (!/[a-z]/.test(password)) return 'Password must include a lowercase letter.';
  if (!/[0-9]/.test(password)) return 'Password must include a digit.';
  if (!/[^A-Za-z0-9]/.test(password)) return 'Password must include a special character.';
  return null;
}

interface RegisterPageProps {
  embedded?: boolean;
  onUserCreated?: (user: AdminUser) => void;
}

export function RegisterPage({ embedded = false, onUserCreated }: RegisterPageProps) {
  const navigate = useNavigate();

  const [fullName, setFullName] = useState('');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [role, setRole] = useState<AppRole>('Agent');
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setSuccess(null);

    if (fullName.trim().length < 2) {
      setError('Full name must be at least 2 characters.');
      return;
    }
    if (!email.trim()) {
      setError('Email is required.');
      return;
    }

    const passwordError = validatePassword(password);
    if (passwordError) {
      setError(passwordError);
      return;
    }

    setSubmitting(true);
    try {
      const created = await registerUserByAdmin({
        full_name: fullName.trim(),
        email: email.trim(),
        password,
        role,
      });

      setFullName('');
      setEmail('');
      setPassword('');
      setRole('Agent');

      if (onUserCreated) {
        onUserCreated(created);
      }
      if (!embedded) {
        void navigate('/admin', { replace: true });
      } else {
        setSuccess(`Created ${role} account for ${created.email}.`);
      }
    } catch (err: unknown) {
      if (err instanceof ApiError) {
        setError(err.message);
      } else {
        setError('Unable to register user right now.');
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <section
      className={`card ${embedded ? '' : 'auth-card'}`}
      aria-label="Register new user"
    >
      <div className="section-header">
        <h2>{embedded ? 'Register New User' : 'Admin: Register New User'}</h2>
        <p className="muted-text">
          Only administrators can create Agent or Admin accounts.
        </p>
      </div>

      {success && (
        <div className="inline-alert inline-alert--success" role="status">
          {success}
        </div>
      )}

      {error && (
        <div className="inline-alert inline-alert--error" role="alert">
          {error}
        </div>
      )}

      <form className="ticket-form" onSubmit={(e) => void handleSubmit(e)} noValidate>
        <div className="form-row">
          <div className="form-field">
            <label htmlFor="register-name">Full Name</label>
            <input
              id="register-name"
              type="text"
              autoComplete="off"
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
              disabled={submitting}
              required
            />
          </div>

          <div className="form-field">
            <label htmlFor="register-email">Email</label>
            <input
              id="register-email"
              type="email"
              autoComplete="off"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              disabled={submitting}
              required
            />
          </div>
        </div>

        <div className="form-row">
          <div className="form-field">
            <label htmlFor="register-password">Temporary Password</label>
            <input
              id="register-password"
              type="password"
              autoComplete="new-password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              disabled={submitting}
              required
            />
            <span className="muted-text">
              Min 8 chars with uppercase, lowercase, digit, and symbol.
            </span>
          </div>

          <div className="form-field">
            <label htmlFor="register-role">Role</label>
            <select
              id="register-role"
              value={role}
              onChange={(e) => setRole(e.target.value as AppRole)}
              disabled={submitting}
            >
              <option value="Agent">Agent</option>
              <option value="Admin">Admin</option>
            </select>
          </div>
        </div>

        <div className="form-actions">
          {!embedded && (
            <Link to="/admin" className="btn btn-secondary">
              Back to Admin
            </Link>
          )}
          <button type="submit" className="btn btn-primary" disabled={submitting}>
            {submitting ? 'Registering...' : 'Register User'}
          </button>
        </div>
      </form>
    </section>
  );
}
