export type AppRole = 'Admin' | 'Agent';

export interface UserInfo {
  id: string;
  email: string;
  full_name: string;
  roles: AppRole[];
}

export interface AuthResponse {
  access_token: string;
  token_type: string;
  expires_in_seconds: number;
  user: UserInfo;
}

export interface LoginPayload {
  email: string;
  password: string;
}

export interface RegisterPayload {
  full_name: string;
  email: string;
  password: string;
  role: AppRole;
}

export interface AdminUser {
  id: string;
  email: string;
  full_name: string;
  roles: AppRole[];
  created_at: string;
  lockout_end: string | null;
}

export interface PurgeClosedTicketsResult {
  deleted_count: number;
}

export interface AssigneeTicketStatusSummary {
  user_id: string | null;
  full_name: string;
  email: string | null;
  open: number;
  in_progress: number;
  closed: number;
  total: number;
}
