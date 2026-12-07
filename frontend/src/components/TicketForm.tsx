import { useState, type FormEvent } from 'react';
import { ApiError } from '../api/ticketApi';
import {
  PRIORITY_LABELS,
  STATUS_LABELS,
  TICKET_PRIORITIES,
  TICKET_STATUSES,
  type AssigneeOption,
  type TicketPriority,
  type TicketStatus,
} from '../types/ticket';

export const TITLE_MAX_LENGTH = 120;
export const DESCRIPTION_MAX_LENGTH = 2000;

export interface TicketFormValues {
  title: string;
  description: string;
  status: TicketStatus;
  priority: TicketPriority;
  assignedToUserId: string | null;
}

interface TicketFormProps {
  mode: 'create' | 'edit';
  initialValues?: TicketFormValues;
  canAssign?: boolean;
  assignees?: readonly AssigneeOption[];
  submitLabel: string;
  onSubmit: (values: TicketFormValues) => Promise<void>;
  onCancel?: () => void;
}

interface FieldErrors {
  title?: string;
  description?: string;
}

const DEFAULT_VALUES: TicketFormValues = {
  title: '',
  description: '',
  status: 'open',
  priority: 'medium',
  assignedToUserId: null,
};

function validateValues(values: TicketFormValues): FieldErrors {
  const errors: FieldErrors = {};
  const trimmedTitle = values.title.trim();

  if (trimmedTitle.length === 0) {
    errors.title = 'Title is required.';
  } else if (trimmedTitle.length > TITLE_MAX_LENGTH) {
    errors.title = `Title must be ${TITLE_MAX_LENGTH} characters or fewer.`;
  }

  if (values.description.trim().length > DESCRIPTION_MAX_LENGTH) {
    errors.description = `Description must be ${DESCRIPTION_MAX_LENGTH} characters or fewer.`;
  }

  return errors;
}

export function TicketForm({
  mode,
  initialValues = DEFAULT_VALUES,
  canAssign = false,
  assignees = [],
  submitLabel,
  onSubmit,
  onCancel,
}: TicketFormProps) {
  const [values, setValues] = useState<TicketFormValues>(initialValues);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [touched, setTouched] = useState<{ title?: boolean; description?: boolean }>({});
  const [serverError, setServerError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleTitleChange = (nextTitle: string) => {
    const nextValues = { ...values, title: nextTitle };
    setValues(nextValues);
    if (touched.title) {
      setErrors(validateValues(nextValues));
    }
  };

  const handleDescriptionChange = (nextDescription: string) => {
    const nextValues = { ...values, description: nextDescription };
    setValues(nextValues);
    if (touched.description) {
      setErrors(validateValues(nextValues));
    }
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setServerError(null);
    setTouched({ title: true, description: true });

    const clientErrors = validateValues(values);
    setErrors(clientErrors);
    if (Object.keys(clientErrors).length > 0) {
      return;
    }

    setSubmitting(true);
    try {
      await onSubmit({
        ...values,
        title: values.title.trim(),
        description: values.description.trim(),
      });

      if (mode === 'create') {
        setValues(DEFAULT_VALUES);
        setErrors({});
        setTouched({});
      }
    } catch (err: unknown) {
      if (err instanceof ApiError) {
        const apiFieldErrors: FieldErrors = {};
        if (err.fieldErrors.title?.[0]) apiFieldErrors.title = err.fieldErrors.title[0];
        if (err.fieldErrors.description?.[0]) apiFieldErrors.description = err.fieldErrors.description[0];

        if (Object.keys(apiFieldErrors).length > 0) {
          setErrors(apiFieldErrors);
        }
        setServerError(err.message);
      } else if (err instanceof Error) {
        setServerError(err.message);
      } else {
        setServerError('Something went wrong while saving the ticket.');
      }
    } finally {
      setSubmitting(false);
    }
  };

  const titleLength = values.title.length;

  return (
    <form className="ticket-form" onSubmit={(e) => void handleSubmit(e)} noValidate>
      {serverError && (
        <div className="inline-alert inline-alert--error" role="alert">
          {serverError}
        </div>
      )}

      <div className="form-field">
        <div className="form-label-row">
          <label htmlFor={`ticket-title-${mode}`}>
            Title <span className="required-mark" aria-hidden="true">*</span>
          </label>
          <span
            className={`char-counter ${titleLength > TITLE_MAX_LENGTH ? 'char-counter--over' : ''}`}
          >
            {titleLength}/{TITLE_MAX_LENGTH}
          </span>
        </div>
        <input
          id={`ticket-title-${mode}`}
          name="title"
          type="text"
          value={values.title}
          onChange={(e) => handleTitleChange(e.target.value)}
          onBlur={() => {
            setTouched((prev) => ({ ...prev, title: true }));
            setErrors(validateValues(values));
          }}
          placeholder="e.g., SSO login redirects to 404 after password reset"
          aria-invalid={Boolean(errors.title)}
          aria-describedby={errors.title ? `ticket-title-error-${mode}` : undefined}
          disabled={submitting}
          required
        />
        {errors.title && (
          <p id={`ticket-title-error-${mode}`} className="field-error" role="alert">
            {errors.title}
          </p>
        )}
      </div>

      <div className="form-field">
        <div className="form-label-row">
          <label htmlFor={`ticket-description-${mode}`}>Description</label>
          <span className="char-counter">
            {values.description.length}/{DESCRIPTION_MAX_LENGTH}
          </span>
        </div>
        <textarea
          id={`ticket-description-${mode}`}
          name="description"
          rows={3}
          value={values.description}
          onChange={(e) => handleDescriptionChange(e.target.value)}
          onBlur={() => {
            setTouched((prev) => ({ ...prev, description: true }));
            setErrors(validateValues(values));
          }}
          placeholder="Steps to reproduce, affected customer, or environment details..."
          aria-invalid={Boolean(errors.description)}
          aria-describedby={errors.description ? `ticket-description-error-${mode}` : undefined}
          disabled={submitting}
        />
        {errors.description && (
          <p id={`ticket-description-error-${mode}`} className="field-error" role="alert">
            {errors.description}
          </p>
        )}
      </div>

      <div className="form-row">
        <div className="form-field">
          <label htmlFor={`ticket-priority-${mode}`}>Priority</label>
          <select
            id={`ticket-priority-${mode}`}
            name="priority"
            value={values.priority}
            onChange={(e) =>
              setValues((prev) => ({ ...prev, priority: e.target.value as TicketPriority }))
            }
            disabled={submitting}
          >
            {TICKET_PRIORITIES.map((priority) => (
              <option key={priority} value={priority}>
                {PRIORITY_LABELS[priority]}
              </option>
            ))}
          </select>
        </div>

        {mode === 'edit' && (
          <div className="form-field">
            <label htmlFor={`ticket-status-${mode}`}>Status</label>
            <select
              id={`ticket-status-${mode}`}
              name="status"
              value={values.status}
              onChange={(e) =>
                setValues((prev) => ({ ...prev, status: e.target.value as TicketStatus }))
              }
              disabled={submitting}
            >
              {TICKET_STATUSES.map((status) => (
                <option key={status} value={status}>
                  {STATUS_LABELS[status]}
                </option>
              ))}
            </select>
          </div>
        )}

        {canAssign && (
          <div className="form-field">
            <label htmlFor={`ticket-assignee-${mode}`}>Assign To</label>
            <select
              id={`ticket-assignee-${mode}`}
              name="assigned_to_user_id"
              value={values.assignedToUserId ?? ''}
              onChange={(e) =>
                setValues((prev) => ({
                  ...prev,
                  assignedToUserId: e.target.value ? e.target.value : null,
                }))
              }
              disabled={submitting}
            >
              <option value="">Unassigned</option>
              {assignees.map((user) => (
                <option key={user.id} value={user.id}>
                  {user.full_name} ({user.roles[0] ?? 'Agent'})
                </option>
              ))}
            </select>
          </div>
        )}
      </div>

      <div className="form-actions">
        {onCancel && (
          <button type="button" className="btn btn-secondary" onClick={onCancel} disabled={submitting}>
            Cancel
          </button>
        )}
        <button type="submit" className="btn btn-primary" disabled={submitting}>
          {submitting ? 'Saving...' : submitLabel}
        </button>
      </div>
    </form>
  );
}
