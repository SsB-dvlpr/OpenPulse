import { useQueryClient } from '@tanstack/react-query';
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react';
import {
  getAccessToken,
  setAccessToken,
  setOnUnauthorizedHandler,
} from '../services/apiClient';
import { authApi } from '../services/authApi';
import type {
  LoginRequest,
  RegisterRequest,
  UserProfileResponse,
} from '../types/api';

interface AuthContextValue {
  user: UserProfileResponse | null;
  isAuthenticated: boolean;
  isLoading: boolean;
  login: (payload: LoginRequest) => Promise<void>;
  register: (payload: RegisterRequest) => Promise<void>;
  logout: () => Promise<void>;
  refreshProfile: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [user, setUser] = useState<UserProfileResponse | null>(null);
  const [isLoading, setIsLoading] = useState(true);

  const clearSession = useCallback(() => {
    setAccessToken(null);
    setUser(null);
    queryClient.clear();
  }, [queryClient]);

  useEffect(() => {
    setOnUnauthorizedHandler(clearSession);
    return () => setOnUnauthorizedHandler(null);
  }, [clearSession]);

  // Restore session silently via HttpOnly refresh cookie or in-memory token on app bootstrap.
  useEffect(() => {
    let active = true;

    async function bootstrapSession() {
      try {
        if (getAccessToken()) {
          const profile = await authApi.getMe();
          if (active) setUser(profile);
        } else {
          const refreshed = await authApi.refresh();
          if (active) {
            setAccessToken(refreshed.accessToken);
            setUser(refreshed.user);
          }
        }
      } catch {
        if (active) {
          setAccessToken(null);
          setUser(null);
        }
      } finally {
        if (active) {
          setIsLoading(false);
        }
      }
    }

    void bootstrapSession();
    return () => {
      active = false;
    };
  }, []);

  const login = useCallback(async (payload: LoginRequest) => {
    const auth = await authApi.login(payload);
    setAccessToken(auth.accessToken);
    setUser(auth.user);
    queryClient.clear();
  }, [queryClient]);

  const register = useCallback(async (payload: RegisterRequest) => {
    const auth = await authApi.register(payload);
    setAccessToken(auth.accessToken);
    setUser(auth.user);
    queryClient.clear();
  }, [queryClient]);

  const logout = useCallback(async () => {
    try {
      await authApi.logout();
    } catch {
      // Clear local session even if server logout fails (e.g., already expired)
    } finally {
      clearSession();
    }
  }, [clearSession]);

  const refreshProfile = useCallback(async () => {
    const profile = await authApi.getMe();
    setUser(profile);
  }, []);

  const value = useMemo<AuthContextValue>(
    () => ({
      user,
      isAuthenticated: user !== null,
      isLoading,
      login,
      register,
      logout,
      refreshProfile,
    }),
    [user, isLoading, login, register, logout, refreshProfile],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

// oxlint-disable-next-line react/only-export-components
export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth must be used within an AuthProvider.');
  }
  return context;
}
