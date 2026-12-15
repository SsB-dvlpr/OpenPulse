import type { ApiHealthResponse } from '../types/health';

const DEFAULT_API_BASE_URL = 'http://localhost:5000';

export function getApiBaseUrl(): string {
  const configured = import.meta.env.VITE_API_BASE_URL?.trim();
  return configured && configured.length > 0
    ? configured.replace(/\/+$/, '')
    : DEFAULT_API_BASE_URL;
}

export async function fetchApiHealth(signal?: AbortSignal): Promise<ApiHealthResponse> {
  const response = await fetch(`${getApiBaseUrl()}/health`, {
    method: 'GET',
    headers: {
      Accept: 'application/json',
    },
    signal,
  });

  const payload = (await response.json()) as ApiHealthResponse;

  if (!response.ok && !payload?.status) {
    throw new Error(`Health endpoint responded with HTTP ${response.status}`);
  }

  return payload;
}
