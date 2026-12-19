import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { PreferencesProvider } from '../context/PreferencesContext';
import { DashboardPage } from '../pages/DashboardPage';
import { dashboardApi } from '../services/dashboardAndIncidentsApi';

vi.mock('../services/dashboardAndIncidentsApi', () => ({
  dashboardApi: {
    getSummary: vi.fn(),
  },
  incidentsApi: {
    list: vi.fn(),
    listByMonitor: vi.fn(),
  },
}));

describe('DashboardPage empty state', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders em-dashes instead of NaN or null% and shows CTA when user has 0 monitors', async () => {
    vi.mocked(dashboardApi.getSummary).mockResolvedValue({
      totalMonitors: 0,
      activeMonitors: 0,
      upCount: 0,
      downCount: 0,
      pausedCount: 0,
      pendingCount: 0,
      activeIncidentsCount: 0,
      uptime24hPercent: null,
      averageResponseTime24hMs: null,
      recentChecks: [],
      recentIncidents: [],
    });

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <PreferencesProvider>
          <MemoryRouter>
            <DashboardPage />
          </MemoryRouter>
        </PreferencesProvider>
      </QueryClientProvider>,
    );

    expect(await screen.findByText('No monitors configured yet')).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: /create your first monitor/i }),
    ).toHaveAttribute('href', '/monitors/new');

    const dashes = screen.getAllByText('—');
    expect(dashes.length).toBeGreaterThanOrEqual(2);
    expect(screen.queryByText(/NaN/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/null%/i)).not.toBeInTheDocument();
  });
});
