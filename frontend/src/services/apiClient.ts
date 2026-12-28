import type { AuthResponse } from '../types/api';
import { ApiError, createNetworkApiError, parseProblemDetails } from '../utils/problemDetails';

const DEFAULT_API_BASE_URL = 'http://localhost:5000';

let accessTokenInMemory: string | null = null;
let sessionVersion = 0;
let sessionUserId: string | undefined;
let onUnauthorizedHandler: (() => void) | null = null;
let refreshInFlight: Promise<AuthResponse> | null = null;

export function getApiBaseUrl(): string {
  const configured = import.meta.env.VITE_API_BASE_URL;
  if (configured !== undefined) {
    const trimmed = configured.trim();
    if (trimmed === '' || trimmed === '/') {
      return '';
    }
    return trimmed.replace(/\/+$/, '');
  }

  // In production container builds served behind Nginx reverse proxy, use same-origin relative URLs (/api/...).
  return import.meta.env.PROD ? '' : DEFAULT_API_BASE_URL;
}

export function setAccessToken(token: string | null, userId?: string): void {
  sessionVersion++;
  sessionUserId = userId;
  accessTokenInMemory = token;
}

export function getAccessToken(): string | null {
  return accessTokenInMemory;
}

export function setOnUnauthorizedHandler(handler: (() => void) | null): void {
  onUnauthorizedHandler = handler;
}

export interface ApiRequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE';
  body?: unknown;
  signal?: AbortSignal;
  skipAuth?: boolean;
}

export async function apiRequest<T>(
  path: string,
  options: ApiRequestOptions = {},
): Promise<T> {
  const originalToken = accessTokenInMemory;
  const version = sessionVersion;
  let response = await executeFetch(path, options);

  // Attempt one silent refresh via HttpOnly cookie on 401 for protected endpoints.
  if (response.status === 401 && !options.skipAuth && originalToken && version === sessionVersion) {
    try {
      if (originalToken === accessTokenInMemory) {
        const refreshed = await refreshSession();
        if (version === sessionVersion) {
          if (sessionUserId && sessionUserId !== refreshed.user.id) {
            throw new ApiError({ status: 401, title: 'Session changed' });
          }
          accessTokenInMemory = refreshed.accessToken;
        }
      }
      if (version === sessionVersion && accessTokenInMemory) response = await executeFetch(path, options);
    } catch (error) {
      // A transient network error or rate limit should allow another attempt.
      if (!(error instanceof ApiError && error.status === 401)) throw error;
    }
  }

  return handleResponse<T>(response, options.skipAuth ? null : version);
}

async function executeFetch(path: string, options: ApiRequestOptions): Promise<Response> {
  const headers: Record<string, string> = {
    Accept: 'application/json, application/problem+json',
  };

  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  if (!options.skipAuth && accessTokenInMemory) {
    headers.Authorization = `Bearer ${accessTokenInMemory}`;
  }

  try {
    return await fetch(`${getApiBaseUrl()}${path}`, {
      method: options.method ?? 'GET',
      headers,
      credentials: 'include',
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
      signal: options.signal,
    });
  } catch (error) {
    if (options.signal?.aborted) {
      throw error;
    }
    throw createNetworkApiError(error);
  }
}

async function handleResponse<T>(response: Response, version: number | null): Promise<T> {
  if (response.status === 204) {
    return undefined as T;
  }

  const contentType = response.headers.get('content-type') ?? '';
  const isJson =
    contentType.includes('application/json') ||
    contentType.includes('application/problem+json');

  const parsedBody = isJson ? await safeParseJson(response) : undefined;

  if (!response.ok) {
    if (response.status === 401 && version === sessionVersion) {
      setAccessToken(null);
      onUnauthorizedHandler?.();
    }
    throw parseProblemDetails(response.status, parsedBody, response.statusText);
  }

  return parsedBody as T;
}

async function safeParseJson(response: Response): Promise<unknown> {
  try {
    return await response.json();
  } catch {
    return undefined;
  }
}

// Bootstrap and concurrent 401 responses must share the same rotating cookie.
export function refreshSession(): Promise<AuthResponse> {
  refreshInFlight ??= apiRequest<AuthResponse>('/api/auth/refresh', {
    method: 'POST',
    skipAuth: true,
  }).finally(() => {
    refreshInFlight = null;
  });
  return refreshInFlight;
}
