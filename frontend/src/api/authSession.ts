import type { UserInfo } from '../types/auth';

type SessionListener = (user: UserInfo | null) => void;

// Access token is kept exclusively in memory (never localStorage/sessionStorage)
// to prevent theft via XSS. Session persistence across reloads uses the HttpOnly refresh cookie.
let accessToken: string | null = null;
const listeners = new Set<SessionListener>();

export function getAccessToken(): string | null {
  return accessToken;
}

export function setSessionTokens(token: string | null, user: UserInfo | null): void {
  accessToken = token;
  for (const listener of listeners) {
    listener(user);
  }
}

export function subscribeSessionChanges(listener: SessionListener): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}
