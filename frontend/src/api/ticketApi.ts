import type {
  CreateTicketPayload,
  PagedResult,
  ProblemDetails,
  Ticket,
  TicketQueryParams,
  TicketStatus,
  TicketSummary,
  UpdateTicketPayload,
} from '../types/ticket';

const API_BASE = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? '';

export class ApiError extends Error {
  public readonly status: number;
  public readonly fieldErrors: Record<string, string[]>;

  constructor(message: string, status: number, fieldErrors: Record<string, string[]> = {}) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.fieldErrors = fieldErrors;
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function parseProblemDetails(body: unknown): ProblemDetails {
  if (!isRecord(body)) {
    return {};
  }

  const parsedErrors: Record<string, string[]> = {};
  if (isRecord(body.errors)) {
    for (const [key, val] of Object.entries(body.errors)) {
      if (Array.isArray(val)) {
        parsedErrors[key.toLowerCase()] = val.filter((item): item is string => typeof item === 'string');
      }
    }
  }

  return {
    title: typeof body.title === 'string' ? body.title : undefined,
    detail: typeof body.detail === 'string' ? body.detail : undefined,
    status: typeof body.status === 'number' ? body.status : undefined,
    errors: parsedErrors,
  };
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${API_BASE}${path}`, {
    ...init,
    headers: {
      'Content-Type': 'application/json',
      ...init?.headers,
    },
  });

  if (!response.ok) {
    let parsed: ProblemDetails = {};
    try {
      const json: unknown = await response.json();
      parsed = parseProblemDetails(json);
    } catch {
      // Response body may be empty or non-JSON
    }

    const firstFieldError = parsed.errors
      ? Object.values(parsed.errors).flat()[0]
      : undefined;
    const message =
      parsed.detail ?? firstFieldError ?? parsed.title ?? `Request failed with status ${response.status}.`;

    throw new ApiError(message, response.status, parsed.errors ?? {});
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export function listTickets(params: TicketQueryParams, signal?: AbortSignal): Promise<PagedResult<Ticket>> {
  const searchParams = new URLSearchParams();
  if (params.status) searchParams.set('status', params.status);
  if (params.priority) searchParams.set('priority', params.priority);
  if (params.search && params.search.trim().length > 0) {
    searchParams.set('search', params.search.trim());
  }
  if (params.page) searchParams.set('page', String(params.page));
  if (params.pageSize) searchParams.set('pageSize', String(params.pageSize));

  const queryString = searchParams.toString();
  const suffix = queryString ? `?${queryString}` : '';
  return request<PagedResult<Ticket>>(`/api/tickets${suffix}`, { signal });
}

export function getTicketSummary(signal?: AbortSignal): Promise<TicketSummary> {
  return request<TicketSummary>('/api/tickets/summary', { signal });
}

export function getTicketById(id: number, signal?: AbortSignal): Promise<Ticket> {
  return request<Ticket>(`/api/tickets/${id}`, { signal });
}

export function createTicket(payload: CreateTicketPayload): Promise<Ticket> {
  return request<Ticket>('/api/tickets', {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export function updateTicket(id: number, payload: UpdateTicketPayload): Promise<Ticket> {
  return request<Ticket>(`/api/tickets/${id}`, {
    method: 'PUT',
    body: JSON.stringify(payload),
  });
}

export function updateTicketStatus(id: number, status: TicketStatus): Promise<Ticket> {
  return request<Ticket>(`/api/tickets/${id}/status`, {
    method: 'PATCH',
    body: JSON.stringify({ status }),
  });
}

export function deleteTicket(id: number): Promise<void> {
  return request<void>(`/api/tickets/${id}`, {
    method: 'DELETE',
  });
}
