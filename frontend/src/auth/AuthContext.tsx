import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react';
import { setSessionTokens, subscribeSessionChanges } from '../api/authSession';
import {
  login as loginApi,
  logout as logoutApi,
  refreshSession,
  register as registerApi,
} from '../api/ticketApi';
import type { AppRole, LoginPayload, RegisterPayload, UserInfo } from '../types/auth';

interface AuthContextValue {
  user: UserInfo | null;
  initializing: boolean;
  isAuthenticated: boolean;
  isAdmin: boolean;
  canManageTickets: boolean;
  hasRole: (role: AppRole) => boolean;
  login: (payload: LoginPayload) => Promise<UserInfo>;
  register: (payload: RegisterPayload) => Promise<UserInfo>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

interface AuthProviderProps {
  children: ReactNode;
  skipInitialRefresh?: boolean;
  initialUser?: UserInfo | null;
}

export function AuthProvider({
  children,
  skipInitialRefresh = false,
  initialUser = null,
}: AuthProviderProps) {
  const [user, setUser] = useState<UserInfo | null>(initialUser);
  const [initializing, setInitializing] = useState(!skipInitialRefresh);

  useEffect(() => {
    const unsubscribe = subscribeSessionChanges((nextUser) => {
      setUser(nextUser);
    });
    return unsubscribe;
  }, []);

  useEffect(() => {
    if (skipInitialRefresh) {
      return;
    }

    let cancelled = false;
    void refreshSession()
      .then((auth) => {
        if (!cancelled) {
          setUser(auth?.user ?? null);
        }
      })
      .finally(() => {
        if (!cancelled) {
          setInitializing(false);
        }
      });

    return () => {
      cancelled = true;
    };
  }, [skipInitialRefresh]);

  const login = useCallback(async (payload: LoginPayload): Promise<UserInfo> => {
    const auth = await loginApi(payload);
    setUser(auth.user);
    return auth.user;
  }, []);

  const register = useCallback(async (payload: RegisterPayload): Promise<UserInfo> => {
    const auth = await registerApi(payload);
    setUser(auth.user);
    return auth.user;
  }, []);

  const logout = useCallback(async (): Promise<void> => {
    await logoutApi();
    setSessionTokens(null, null);
    setUser(null);
  }, []);

  const hasRole = useCallback(
    (role: AppRole): boolean => Boolean(user?.roles.includes(role)),
    [user],
  );

  const value = useMemo<AuthContextValue>(() => {
    const isAuthenticated = user !== null;
    const isAdmin = hasRole('Admin');
    const canManageTickets = isAdmin || hasRole('Agent');

    return {
      user,
      initializing,
      isAuthenticated,
      isAdmin,
      canManageTickets,
      hasRole,
      login,
      register,
      logout,
    };
  }, [user, initializing, hasRole, login, register, logout]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth must be used within an AuthProvider.');
  }
  return context;
}
