import type {
  AdminUser,
  AppRole,
  AssigneeTicketStatusSummary,
  AuthResponse,
  LoginPayload,
  PurgeClosedTicketsResult,
  RegisterPayload,
  UserInfo,
} from '../types/auth';
import type {
  AssigneeOption,
  CreateTicketPayload,
  PagedResult,
  ProblemDetails,
  Ticket,
  TicketQueryParams,
  TicketStatus,
  TicketSummary,
  UpdateTicketPayload,
} from '../types/ticket';
import { getAccessToken, setSessionTokens } from './authSession';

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

let activeRefreshPromise: Promise<AuthResponse | null> | null = null;

export async function refreshSession(): Promise<AuthResponse | null> {
  if (activeRefreshPromise) {
    return activeRefreshPromise;
  }

  activeRefreshPromise = (async () => {
    try {
      const response = await fetch(`${API_BASE}/api/auth/refresh`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
      });

      if (!response.ok) {
        setSessionTokens(null, null);
        return null;
      }

      const data = (await response.json()) as AuthResponse;
      setSessionTokens(data.access_token, data.user);
      return data;
    } catch {
      setSessionTokens(null, null);
      return null;
    } finally {
      activeRefreshPromise = null;
    }
  })();

  return activeRefreshPromise;
}

const NON_REFRESHABLE_AUTH_PATHS = new Set([
  '/api/auth/login',
  '/api/auth/register',
  '/api/auth/refresh',
]);

async function request<T>(
  path: string,
  init?: RequestInit,
  allowRefreshRetry = true,
): Promise<T> {
  const token = getAccessToken();
  const headers = new Headers(init?.headers);
  if (!headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  const response = await fetch(`${API_BASE}${path}`, {
    ...init,
    credentials: 'include',
    headers,
  });

  if (
    response.status === 401
    && allowRefreshRetry
    && !NON_REFRESHABLE_AUTH_PATHS.has(path)
  ) {
    const refreshed = await refreshSession();
    if (refreshed) {
      return request<T>(path, init, false);
    }
  }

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

// Auth API
export async function login(payload: LoginPayload): Promise<AuthResponse> {
  const auth = await request<AuthResponse>(
    '/api/auth/login',
    {
      method: 'POST',
      body: JSON.stringify(payload),
    },
    false,
  );
  setSessionTokens(auth.access_token, auth.user);
  return auth;
}

export async function registerUserByAdmin(payload: RegisterPayload): Promise<AdminUser> {
  return request<AdminUser>('/api/auth/register', {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export async function logout(): Promise<void> {
  try {
    await request<void>('/api/auth/logout', { method: 'POST' }, false);
  } finally {
    setSessionTokens(null, null);
  }
}

export function getCurrentUser(): Promise<UserInfo> {
  return request<UserInfo>('/api/auth/me');
}

// Admin API
export function getAdminUsers(signal?: AbortSignal): Promise<AdminUser[]> {
  return request<AdminUser[]>('/api/admin/users', { signal });
}

export function updateAdminUserRole(userId: string, role: AppRole): Promise<AdminUser> {
  return request<AdminUser>(`/api/admin/users/${encodeURIComponent(userId)}/role`, {
    method: 'PUT',
    body: JSON.stringify({ role }),
  });
}

export function purgeClosedTickets(): Promise<PurgeClosedTicketsResult> {
  return request<PurgeClosedTicketsResult>('/api/admin/tickets/closed', {
    method: 'DELETE',
  });
}

export function getAssigneeTicketStatusSummary(
  signal?: AbortSignal,
): Promise<AssigneeTicketStatusSummary[]> {
  return request<AssigneeTicketStatusSummary[]>('/api/admin/tickets/status-by-assignee', {
    signal,
  });
}

// Ticket API
export function listTickets(params: TicketQueryParams, signal?: AbortSignal): Promise<PagedResult<Ticket>> {
  const searchParams = new URLSearchParams();
  if (params.status) searchParams.set('status', params.status);
  if (params.priority) searchParams.set('priority', params.priority);
  if (params.assignedToUserId) searchParams.set('assignedToUserId', params.assignedToUserId);
  if (params.search && params.search.trim().length > 0) {
    searchParams.set('search', params.search.trim());
  }
  if (params.page) searchParams.set('page', String(params.page));
  if (params.pageSize) searchParams.set('pageSize', String(params.pageSize));

  const queryString = searchParams.toString();
  const suffix = queryString ? `?${queryString}` : '';
  return request<PagedResult<Ticket>>(`/api/tickets${suffix}`, { signal });
}

export function getTicketAssignees(signal?: AbortSignal): Promise<AssigneeOption[]> {
  return request<AssigneeOption[]>('/api/tickets/assignees', { signal });
}

export function assignTicket(id: number, assignedToUserId: string | null): Promise<Ticket> {
  return request<Ticket>(`/api/tickets/${id}/assign`, {
    method: 'PATCH',
    body: JSON.stringify({ assigned_to_user_id: assignedToUserId }),
  });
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
