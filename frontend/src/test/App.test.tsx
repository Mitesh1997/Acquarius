import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import App from '../App';
import type { PagedResult, Ticket, TicketSummary } from '../types/ticket';

const SAMPLE_TICKETS: Ticket[] = [
  {
    id: 1,
    title: 'Checkout fails on Safari',
    description: 'Apple Pay modal closes immediately.',
    status: 'open',
    priority: 'high',
    created_at: '2026-05-01T10:00:00Z',
    updated_at: '2026-05-01T10:00:00Z',
  },
  {
    id: 2,
    title: 'Export CSV encoding',
    description: null,
    status: 'in_progress',
    priority: 'medium',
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

describe('Support Ticket Tracker App', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('loads summary and tickets from the API', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = getRequestUrl(input);
      if (url.includes('/api/tickets/summary')) {
        return Promise.resolve(jsonResponse(SAMPLE_SUMMARY));
      }
      const paged: PagedResult<Ticket> = {
        items: SAMPLE_TICKETS,
        page: 1,
        page_size: 10,
        total_count: 2,
        total_pages: 1,
      };
      return Promise.resolve(jsonResponse(paged));
    });

    render(<App />);

    expect(await screen.findAllByText('Checkout fails on Safari')).toHaveLength(2);
    expect(screen.getAllByText('Export CSV encoding')).toHaveLength(2);
    expect(fetchMock).toHaveBeenCalled();
  });

  it('validates required title and max length before calling POST /api/tickets', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = getRequestUrl(input);
      if (url.includes('/api/tickets/summary')) {
        return Promise.resolve(jsonResponse(SAMPLE_SUMMARY));
      }
      return Promise.resolve(
        jsonResponse({ items: [], page: 1, page_size: 10, total_count: 0, total_pages: 0 }),
      );
    });

    render(<App />);
    const user = userEvent.setup();

    await screen.findByText('No support tickets yet');

    await user.click(screen.getByRole('button', { name: 'Create Ticket' }));
    expect(await screen.findByText('Title is required.')).toBeInTheDocument();

    const titleInput = screen.getByLabelText(/Title/);
    await user.type(titleInput, 'X'.repeat(121));
    await user.click(screen.getByRole('button', { name: 'Create Ticket' }));

    expect(await screen.findByText('Title must be 120 characters or fewer.')).toBeInTheDocument();

    const postCalls = fetchMock.mock.calls.filter(([, init]) => init?.method === 'POST');
    expect(postCalls).toHaveLength(0);
  });

  it('shows API error state when ticket fetch fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = getRequestUrl(input);
      if (url.includes('/api/tickets/summary')) {
        return Promise.resolve(jsonResponse(SAMPLE_SUMMARY));
      }
      return Promise.resolve(
        jsonResponse({ title: 'Service unavailable', detail: 'Database unreachable' }, 503),
      );
    });

    render(<App />);

    expect(await screen.findByText('Could not load tickets')).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.getByText('Database unreachable')).toBeInTheDocument();
    });
  });

  it('filters tickets by status and triggers delete confirmation modal', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = getRequestUrl(input);
      if (url.includes('/api/tickets/summary')) {
        return Promise.resolve(jsonResponse(SAMPLE_SUMMARY));
      }
      if (init?.method === 'DELETE') {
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

    render(<App />);
    const user = userEvent.setup();

    await screen.findAllByText('Checkout fails on Safari');

    await user.click(screen.getByRole('button', { name: 'In Progress' }));
    await waitFor(() => {
      const filteredCall = fetchMock.mock.calls.find(([req]) =>
        getRequestUrl(req).includes('/api/tickets?status=in_progress'),
      );
      expect(filteredCall).toBeDefined();
    });

    const deleteButtons = screen.getAllByRole('button', { name: 'Delete' });
    await user.click(deleteButtons[0]!);
    expect(await screen.findByRole('dialog')).toBeInTheDocument();

    const confirmButtons = screen.getAllByRole('button', { name: 'Delete' });
    await user.click(confirmButtons[confirmButtons.length - 1]!);

    await waitFor(() => {
      const deleteCall = fetchMock.mock.calls.find(([, init]) => init?.method === 'DELETE');
      expect(deleteCall).toBeDefined();
    });
  });
});
