import { afterEach, describe, expect, it, vi } from 'vitest';
import { apiRequest, getAccessToken, setAccessToken } from '../services/apiClient';
import { authApi } from '../services/authApi';

const renewed = { accessToken: 'renewed', user: { id: 'one' } };
const unauthorized = () => new Response(null, { status: 401 });

afterEach(() => {
  setAccessToken(null);
  vi.unstubAllGlobals();
});

describe('session renewal', () => {
  it('shares one refresh on simultaneous app starts', async () => {
    const fetch = vi.fn().mockResolvedValue(Response.json(renewed));
    vi.stubGlobal('fetch', fetch);
    const sessions = await Promise.all([authApi.refresh(), authApi.refresh()]);
    expect(sessions).toEqual([renewed, renewed]);
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it('retries logout with a fresh bearer token after expiry', async () => {
    setAccessToken('expired', 'one');
    const fetch = vi.fn()
      .mockResolvedValueOnce(unauthorized())
      .mockResolvedValueOnce(Response.json(renewed))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));
    vi.stubGlobal('fetch', fetch);
    await authApi.logout();
    expect(fetch).toHaveBeenCalledTimes(3);
    expect(fetch.mock.calls[1][0]).toMatch(/\/auth\/refresh$/);
    expect(fetch.mock.calls[2][0]).toMatch(/\/auth\/logout$/);
    expect(fetch.mock.calls[2][1].headers.Authorization).toBe('Bearer renewed');
  });

  it('keeps the session available for retry if refresh is rate limited', async () => {
    setAccessToken('expired', 'one');
    vi.stubGlobal('fetch', vi.fn().mockResolvedValueOnce(unauthorized())
      .mockResolvedValueOnce(new Response(null, { status: 429 })));
    await expect(authApi.logout()).rejects.toMatchObject({ status: 429 });
    expect(getAccessToken()).toBe('expired');
  });

  it('never replays a mutation under a different account after a cookie change', async () => {
    setAccessToken('expired', 'one');
    const fetch = vi.fn().mockResolvedValueOnce(unauthorized())
      .mockResolvedValueOnce(Response.json({ ...renewed, user: { id: 'two' } }));
    vi.stubGlobal('fetch', fetch);
    await expect(apiRequest('/api/monitors', { method: 'POST' })).rejects.toMatchObject({ status: 401 });
    expect(getAccessToken()).toBeNull();
    expect(fetch).toHaveBeenCalledTimes(2);
  });
});
