import type {
  AuthResponse,
  LoginRequest,
  RegisterRequest,
  UserProfileResponse,
} from '../types/api';
import { apiRequest } from './apiClient';

export const authApi = {
  register(payload: RegisterRequest) {
    return apiRequest<AuthResponse>('/api/auth/register', {
      method: 'POST',
      body: payload,
      skipAuth: true,
    });
  },

  login(payload: LoginRequest) {
    return apiRequest<AuthResponse>('/api/auth/login', {
      method: 'POST',
      body: payload,
      skipAuth: true,
    });
  },

  refresh() {
    return apiRequest<AuthResponse>('/api/auth/refresh', {
      method: 'POST',
      skipAuth: true,
    });
  },

  logout() {
    return apiRequest<void>('/api/auth/logout', {
      method: 'POST',
      skipAuthRetry: true,
    });
  },

  getMe(signal?: AbortSignal) {
    return apiRequest<UserProfileResponse>('/api/auth/me', {
      method: 'GET',
      signal,
    });
  },
};
