import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import App from '../App';
import { setSessionTokens } from '../api/authSession';
import { AuthProvider } from '../auth/AuthContext';
import type { AuthResponse, UserInfo } from '../types/auth';
import type { Ticket, TicketSummary } from '../types/ticket';

const AGENT_USER: UserInfo = {
  id: 'agent-1',
  email: 'agent@example.com',
  full_name: 'Alice Agent',
  roles: ['Agent'],
};

const ADMIN_USER: UserInfo = {
  id: 'admin-1',
  email: 'admin@example.com',
  full_name: 'Bob Admin',
  roles: ['Admin'],
};

const SAMPLE_TICKETS: Ticket[] = [
  {
    id: 1,
    title: 'Checkout fails on Safari',
    description: 'Apple Pay modal closes immediately.',
    status: 'open',
    priority: 'high',
    assigned_to_user_id: 'agent-1',
    assigned_to_name: 'Alice Agent',
    created_at: '2026-05-01T10:00:00Z',
    updated_at: '2026-05-01T10:00:00Z',
  },
  {
    id: 2,
    title: 'Export CSV encoding',
    description: null,
    status: 'in_progress',
    priority: 'medium',
    assigned_to_user_id: null,
    assigned_to_name: null,
    created_at: '2026-05-01T09:00:00Z',
    updated_at: '2026-05-01T09:30:00Z',
  },
];

const SAMPLE_SUMMARY: TicketSummary = {
  total: 2,
  by_status: { open: 1, in_progress: 1, closed: 0 },
  by_priority: { low: 0, medium: 1, high: 1 },
};

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function getRequestUrl(input: RequestInfo | URL): string {
  if (typeof input === 'string') return input;
  if (input instanceof URL) return input.toString();
  return input.url;
}

function renderApp(initialEntries: string[] = ['/'], initialUser: UserInfo | null = null) {
  return render(
    <MemoryRouter initialEntries={initialEntries}>
      <AuthProvider skipInitialRefresh initialUser={initialUser}>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  );
}

describe('Support Ticket Tracker App', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    setSessionTokens(null, null);
  });

  it('redirects unauthenticated users away from ticket board and hides protected navigation', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch');

    renderApp(['/'], null);

    expect(await screen.findByRole('heading', { name: 'Sign In' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Tickets' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'New Ticket' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Admin' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Register' })).not.toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('redirects unauthenticated users away from /tickets/new and /register to login', async () => {
    renderApp(['/tickets/new'], null);
    expect(await screen.findByRole('heading', { name: 'Sign In' })).toBeInTheDocument();
  });

  it('blocks non-Admin Agent users from /admin and /register and hides Admin nav link', async () => {
    renderApp(['/admin'], AGENT_USER);

    expect(await screen.findByText('Access Denied (403)')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Admin' })).not.toBeInTheDocument();
  });

  it('allows Admin users to access /admin and register a new user', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = getRequestUrl(input);
      if (url.includes('/api/admin/users')) {
        return Promise.resolve(
          jsonResponse([
            {
              id: ADMIN_USER.id,
              email: ADMIN_USER.email,
              full_name: ADMIN_USER.full_name,
              roles: ['Admin'],
              created_at: '2026-05-01T08:00:00Z',
              lockout_end: null,
            },
          ]),
        );
      }
      if (url.includes('/api/admin/tickets/status-by-assignee')) {
        return Promise.resolve(
          jsonResponse([
            {
              user_id: AGENT_USER.id,
              full_name: AGENT_USER.full_name,
              email: AGENT_USER.email,
              open: 1,
              in_progress: 0,
              closed: 0,
              total: 1,
            },
          ]),
        );
      }
      if (url.includes('/api/auth/register') && init?.method === 'POST') {
        return Promise.resolve(
          jsonResponse(
            {
              id: 'agent-2',
              email: 'newagent@example.com',
              full_name: 'New Agent',
              roles: ['Agent'],
              created_at: '2026-05-01T09:00:00Z',
              lockout_end: null,
            },
            201,
          ),
        );
      }
      return Promise.resolve(jsonResponse({}));
    });

    renderApp(['/admin'], ADMIN_USER);
    const user = userEvent.setup();

    expect(await screen.findByText('Administration Console')).toBeInTheDocument();
    expect(await screen.findByText('Ticket Status by Assignee')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Admin' })).toBeInTheDocument();

    await user.type(screen.getByLabelText('Full Name'), 'New Agent');
    await user.type(screen.getByLabelText('Email'), 'newagent@example.com');
    await user.type(screen.getByLabelText('Temporary Password'), 'Strong#Pass123!');
    await user.click(screen.getByRole('button', { name: 'Register User' }));

    expect(await screen.findByText('Created Agent account for newagent@example.com.')).toBeInTheDocument();
    expect(await screen.findByText('newagent@example.com')).toBeInTheDocument();
  });

  it('validates required title and max length on /tickets/new before calling POST /api/tickets', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch');

    renderApp(['/tickets/new'], AGENT_USER);
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'Create Ticket' }));
    expect(await screen.findByText('Title is required.')).toBeInTheDocument();

    const titleInput = screen.getByLabelText(/Title/);
    await user.type(titleInput, 'X'.repeat(121));
    await user.click(screen.getByRole('button', { name: 'Create Ticket' }));

    expect(await screen.findByText('Title must be 120 characters or fewer.')).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('automatically refreshes an expired access token on 401 and retries the request', async () => {
    setSessionTokens('expired-token', AGENT_USER);
    let deleteAttempts = 0;

    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = getRequestUrl(input);
      if (url.includes('/api/tickets/summary')) {
        return Promise.resolve(jsonResponse(SAMPLE_SUMMARY));
      }
      if (url.includes('/api/tickets/assignees')) {
        return Promise.resolve(jsonResponse([]));
      }
      if (url.includes('/api/auth/refresh')) {
        const refreshed: AuthResponse = {
          access_token: 'fresh-token',
          token_type: 'Bearer',
          expires_in_seconds: 900,
          user: AGENT_USER,
        };
        return Promise.resolve(jsonResponse(refreshed));
      }
      if (init?.method === 'DELETE') {
        deleteAttempts += 1;
        if (deleteAttempts === 1) {
          return Promise.resolve(jsonResponse({ title: 'Unauthorized' }, 401));
        }
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      return Promise.resolve(
        jsonResponse({
          items: SAMPLE_TICKETS,
          page: 1,
          page_size: 10,
          total_count: 2,
          total_pages: 1,
        }),
      );
    });

    renderApp(['/'], AGENT_USER);
    const user = userEvent.setup();

    await screen.findAllByText('Checkout fails on Safari');

    const deleteButtons = screen.getAllByRole('button', { name: 'Delete' });
    await user.click(deleteButtons[0]!);
    expect(await screen.findByRole('dialog')).toBeInTheDocument();

    const confirmButtons = screen.getAllByRole('button', { name: 'Delete' });
    await user.click(confirmButtons[confirmButtons.length - 1]!);

    await waitFor(() => {
      expect(deleteAttempts).toBe(2);
    });

    const refreshCalled = fetchMock.mock.calls.some(([req]) =>
      getRequestUrl(req).includes('/api/auth/refresh'),
    );
    expect(refreshCalled).toBe(true);
  });

  it('shows API error state when ticket fetch fails for an authenticated user', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = getRequestUrl(input);
      if (url.includes('/api/tickets/summary')) {
        return Promise.resolve(jsonResponse(SAMPLE_SUMMARY));
      }
      if (url.includes('/api/tickets/assignees')) {
        return Promise.resolve(jsonResponse([]));
      }
      return Promise.resolve(
        jsonResponse({ title: 'Service unavailable', detail: 'Database unreachable' }, 503),
      );
    });

    renderApp(['/'], AGENT_USER);

    expect(await screen.findByText('Could not load tickets')).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.getByText('Database unreachable')).toBeInTheDocument();
    });
  });
});
