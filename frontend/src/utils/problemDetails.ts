import type { ProblemDetails } from '../types/api';

export class ApiError extends Error {
  public readonly status: number;
  public readonly title: string;
  public readonly detail?: string;
  public readonly traceId?: string;
  public readonly fieldErrors: Record<string, string[]>;
  public readonly isNetworkError: boolean;

  constructor(params: {
    status: number;
    title: string;
    detail?: string;
    traceId?: string;
    fieldErrors?: Record<string, string[]>;
    isNetworkError?: boolean;
  }) {
    super(params.detail ?? params.title);
    this.name = 'ApiError';
    this.status = params.status;
    this.title = params.title;
    this.detail = params.detail;
    this.traceId = params.traceId;
    this.fieldErrors = normalizeFieldErrors(params.fieldErrors);
    this.isNetworkError = params.isNetworkError ?? false;
  }

  public getFieldError(fieldName: string): string | undefined {
    const key = fieldName.toLowerCase();
    const messages = this.fieldErrors[key];
    return messages && messages.length > 0 ? messages[0] : undefined;
  }
}

function normalizeFieldErrors(
  errors?: Record<string, string[]>,
): Record<string, string[]> {
  if (!errors) {
    return {};
  }

  const normalized: Record<string, string[]> = {};
  for (const [key, value] of Object.entries(errors)) {
    if (Array.isArray(value) && value.length > 0) {
      normalized[key.toLowerCase()] = value;
    }
  }
  return normalized;
}

export function parseProblemDetails(
  status: number,
  body: unknown,
  fallbackStatusText?: string,
): ApiError {
  if (body && typeof body === 'object') {
    const problem = body as ProblemDetails;
    const title =
      problem.title?.trim() ||
      defaultTitleForStatus(status, fallbackStatusText);
    const detail = problem.detail?.trim() || undefined;
    const fieldErrors = problem.errors;

    return new ApiError({
      status: problem.status ?? status,
      title,
      detail,
      traceId: problem.traceId,
      fieldErrors,
    });
  }

  return new ApiError({
    status,
    title: defaultTitleForStatus(status, fallbackStatusText),
  });
}

export function createNetworkApiError(cause?: unknown): ApiError {
  const detail =
    cause instanceof Error && cause.message
      ? `Unable to reach the OpenPulse API server (${cause.message}).`
      : 'Unable to reach the OpenPulse API server. Please verify the backend is running.';

  return new ApiError({
    status: 0,
    title: 'Network Error',
    detail,
    isNetworkError: true,
  });
}

export function extractApiError(error: unknown): ApiError {
  if (error instanceof ApiError) {
    return error;
  }
  if (error instanceof Error) {
    return new ApiError({
      status: 0,
      title: 'Unexpected Error',
      detail: error.message,
    });
  }
  return new ApiError({
    status: 0,
    title: 'Unexpected Error',
    detail: 'An unexpected error occurred.',
  });
}

function defaultTitleForStatus(status: number, fallbackText?: string): string {
  switch (status) {
    case 400:
      return 'Validation failed. Please check the highlighted fields.';
    case 401:
      return 'Authentication required. Please sign in again.';
    case 403:
      return 'You do not have permission to perform this action.';
    case 404:
      return 'The requested resource was not found.';
    case 409:
      return 'A conflicting resource already exists.';
    case 429:
      return 'Too many requests. Please wait a moment and try again.';
    case 500:
    case 502:
    case 503:
      return 'The server encountered an error. Please try again shortly.';
    default:
      return fallbackText?.trim() || `Request failed with status ${status}.`;
  }
}
