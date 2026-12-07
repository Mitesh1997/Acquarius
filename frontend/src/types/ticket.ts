export type TicketStatus = 'open' | 'in_progress' | 'closed';
export type TicketPriority = 'low' | 'medium' | 'high';

export const TICKET_STATUSES: readonly TicketStatus[] = ['open', 'in_progress', 'closed'];
export const TICKET_PRIORITIES: readonly TicketPriority[] = ['low', 'medium', 'high'];

export const STATUS_LABELS: Record<TicketStatus, string> = {
  open: 'Open',
  in_progress: 'In Progress',
  closed: 'Closed',
};

export const PRIORITY_LABELS: Record<TicketPriority, string> = {
  low: 'Low',
  medium: 'Medium',
  high: 'High',
};

export interface Ticket {
  id: number;
  title: string;
  description: string | null;
  status: TicketStatus;
  priority: TicketPriority;
  assigned_to_user_id: string | null;
  assigned_to_name: string | null;
  created_by_user_id?: string | null;
  updated_by_user_id?: string | null;
  created_at: string;
  updated_at: string;
}

export interface AssigneeOption {
  id: string;
  full_name: string;
  email: string;
  roles: string[];
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  page_size: number;
  total_count: number;
  total_pages: number;
}

export interface TicketSummary {
  total: number;
  by_status: Record<TicketStatus, number>;
  by_priority: Record<TicketPriority, number>;
}

export interface CreateTicketPayload {
  title: string;
  description?: string | null;
  status?: TicketStatus;
  priority?: TicketPriority;
  assigned_to_user_id?: string | null;
}

export interface UpdateTicketPayload {
  title: string;
  description: string | null;
  status: TicketStatus;
  priority: TicketPriority;
  assigned_to_user_id?: string | null;
}

export interface TicketQueryParams {
  status?: TicketStatus;
  priority?: TicketPriority;
  assignedToUserId?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}
