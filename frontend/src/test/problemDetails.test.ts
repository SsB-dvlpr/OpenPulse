import { describe, expect, it } from 'vitest';
import {
  ApiError,
  createNetworkApiError,
  parseProblemDetails,
} from '../utils/problemDetails';

describe('parseProblemDetails', () => {
  it('parses RFC 7807 validation errors (400) and normalizes field keys case-insensitively', () => {
    const error = parseProblemDetails(400, {
      type: 'https://openpulse.dev/errors/validation',
      title: 'One or more validation errors occurred.',
      status: 400,
      detail: 'Request validation failed.',
      traceId: 'trace-123',
      errors: {
        IntervalSeconds: ['Check interval must be at least 60 seconds.'],
        Url: ['Target URL must not point to localhost or private IP ranges.'],
      },
    });

    expect(error).toBeInstanceOf(ApiError);
    expect(error.status).toBe(400);
    expect(error.title).toBe('One or more validation errors occurred.');
    expect(error.traceId).toBe('trace-123');
    expect(error.getFieldError('intervalSeconds')).toBe(
      'Check interval must be at least 60 seconds.',
    );
    expect(error.getFieldError('url')).toBe(
      'Target URL must not point to localhost or private IP ranges.',
    );
  });

  it('parses 401 Unauthorized responses with sensible fallback title', () => {
    const error = parseProblemDetails(401, {
      status: 401,
      detail: 'Invalid email or password.',
    });

    expect(error.status).toBe(401);
    expect(error.title).toContain('Authentication required');
    expect(error.detail).toBe('Invalid email or password.');
  });

  it('parses 409 Conflict responses cleanly', () => {
    const error = parseProblemDetails(409, {
      title: 'Conflict',
      status: 409,
      detail: 'An account with this email already exists.',
    });

    expect(error.status).toBe(409);
    expect(error.title).toBe('Conflict');
    expect(error.detail).toBe('An account with this email already exists.');
  });

  it('handles non-JSON or empty error bodies gracefully', () => {
    const error = parseProblemDetails(500, null, 'Internal Server Error');

    expect(error.status).toBe(500);
    expect(error.title).toContain('server encountered an error');
    expect(error.isNetworkError).toBe(false);
  });

  it('creates a typed network ApiError when fetch fails', () => {
    const error = createNetworkApiError(new TypeError('Failed to fetch'));

    expect(error.status).toBe(0);
    expect(error.isNetworkError).toBe(true);
    expect(error.title).toBe('Network Error');
    expect(error.detail).toContain('Failed to fetch');
  });
});
