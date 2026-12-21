import type { AuthResponse } from '../types/api';
import { createNetworkApiError, parseProblemDetails } from '../utils/problemDetails';

const DEFAULT_API_BASE_URL = 'http://localhost:5000';

let accessTokenInMemory: string | null = null;
let onUnauthorizedHandler: (() => void) | null = null;
let refreshInFlight: Promise<string | null> | null = null;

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

export function setAccessToken(token: string | null): void {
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
  skipAuthRetry?: boolean;
}

export async function apiRequest<T>(
  path: string,
  options: ApiRequestOptions = {},
): Promise<T> {
  const response = await executeFetch(path, options);

  // Attempt one silent refresh via HttpOnly cookie on 401 for protected endpoints.
  if (response.status === 401 && !options.skipAuth && !options.skipAuthRetry) {
    const newToken = await trySilentRefresh();
    if (newToken) {
      const retried = await executeFetch(path, { ...options, skipAuthRetry: true });
      return handleResponse<T>(retried, options.skipAuth ?? false);
    }

    setAccessToken(null);
    onUnauthorizedHandler?.();
  }

  return handleResponse<T>(response, options.skipAuth ?? false);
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

async function handleResponse<T>(response: Response, skipAuth: boolean): Promise<T> {
  if (response.status === 204) {
    return undefined as T;
  }

  const contentType = response.headers.get('content-type') ?? '';
  const isJson =
    contentType.includes('application/json') ||
    contentType.includes('application/problem+json');

  const parsedBody = isJson ? await safeParseJson(response) : undefined;

  if (!response.ok) {
    if (response.status === 401 && !skipAuth) {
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

export async function trySilentRefresh(): Promise<string | null> {
  if (refreshInFlight) {
    return refreshInFlight;
  }

  refreshInFlight = (async () => {
    try {
      const response = await fetch(`${getApiBaseUrl()}/api/auth/refresh`, {
        method: 'POST',
        headers: { Accept: 'application/json' },
        credentials: 'include',
      });

      if (!response.ok) {
        setAccessToken(null);
        return null;
      }

      const data = (await response.json()) as AuthResponse;
      setAccessToken(data.accessToken);
      return data.accessToken;
    } catch {
      return null;
    } finally {
      refreshInFlight = null;
    }
  })();

  return refreshInFlight;
}
