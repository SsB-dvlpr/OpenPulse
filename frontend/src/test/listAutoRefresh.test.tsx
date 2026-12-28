import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { PreferencesProvider } from '../context/PreferencesContext';
import { IncidentsPage } from '../pages/IncidentsPage';
import { MonitorListPage } from '../pages/MonitorListPage';
import { incidentsApi } from '../services/dashboardAndIncidentsApi';
import { monitorsApi } from '../services/monitorsApi';

vi.mock('../services/monitorsApi', () => ({ monitorsApi: { list: vi.fn() } }));
vi.mock('../services/dashboardAndIncidentsApi', () => ({ incidentsApi: { list: vi.fn() } }));

const page = { page: 1, totalPages: 1, pageSize: 10, totalCount: 1 };
const now = '2026-12-28T10:00:00Z';

function renderList(Page: typeof MonitorListPage, seconds: number) {
  localStorage.setItem('openpulse_auto_refresh_seconds', String(seconds));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <PreferencesProvider>
        <MemoryRouter><Page /></MemoryRouter>
      </PreferencesProvider>
    </QueryClientProvider>,
  );
}

async function advance(ms: number) {
  await act(async () => { await vi.advanceTimersByTimeAsync(ms); });
}

describe('list auto-refresh', () => {
  beforeEach(() => { vi.useFakeTimers(); });
  afterEach(() => {
    vi.useRealTimers();
    vi.resetAllMocks();
    localStorage.removeItem('openpulse_auto_refresh_seconds');
  });

  it('updates a monitor from Up to Down with the same URL at the selected interval', async () => {
    const monitor = {
      id: 'test', name: 'Example', url: 'https://example.com/', httpMethod: 'GET',
      intervalSeconds: 60, timeoutSeconds: 10, isActive: true, consecutiveFailures: 0,
      lastCheckedAt: now, nextCheckAt: now, createdAt: now, updatedAt: now,
    } as const;
    vi.mocked(monitorsApi.list)
      .mockResolvedValueOnce({ ...page, items: [{ ...monitor, status: 'Up' }] })
      .mockResolvedValue({ ...page, items: [{ ...monitor, status: 'Down', consecutiveFailures: 1 }] });
    renderList(MonitorListPage, 15);
    await advance(14900);
    expect(screen.getByText('Up', { selector: 'span' })).toBeInTheDocument();
    expect(monitorsApi.list).toHaveBeenCalledTimes(1);
    await advance(200);
    expect(screen.getByText('Down', { selector: 'span' })).toBeInTheDocument();
    expect(monitorsApi.list).toHaveBeenCalledTimes(2);
  });

  it('shows a newly opened incident and its recovery without navigation', async () => {
    const incident = {
      id: 'outage', monitorId: 'test', monitorName: 'Example', startedAt: now,
      durationSeconds: null, resolvedAt: null, failureCount: 3, initialError: 'Timeout',
    };
    vi.mocked(incidentsApi.list)
      .mockResolvedValueOnce({ ...page, items: [], totalCount: 0 })
      .mockResolvedValueOnce({ ...page, items: [{ ...incident, status: 'Open' }] })
      .mockResolvedValue({ ...page, items: [{ ...incident, status: 'Resolved', resolvedAt: now }] });
    renderList(IncidentsPage, 30);
    await advance(100);
    expect(screen.getByText('No incidents found')).toBeInTheDocument();
    await advance(30000);
    expect(screen.getByText('Open', { selector: 'span' })).toBeInTheDocument();
    await advance(30000);
    expect(screen.getByText('Resolved', { selector: 'span' })).toBeInTheDocument();
  });

  it('respects the manual-only preference', async () => {
    vi.mocked(monitorsApi.list).mockResolvedValue({ ...page, items: [], totalCount: 0 });
    renderList(MonitorListPage, 0);
    await advance(120000);
    expect(monitorsApi.list).toHaveBeenCalledTimes(1);
  });
});
