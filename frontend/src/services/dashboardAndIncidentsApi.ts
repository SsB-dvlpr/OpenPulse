import type {
  DashboardSummaryResponse,
  IncidentListQuery,
  IncidentResponse,
  PagedResult,
} from '../types/api';
import { apiRequest } from './apiClient';

export const incidentsApi = {
  list(query: IncidentListQuery = {}, signal?: AbortSignal) {
    const params = new URLSearchParams();
    if (query.page) params.set('page', String(query.page));
    if (query.pageSize) params.set('pageSize', String(query.pageSize));
    if (query.status) params.set('status', query.status);
    if (query.monitorId) params.set('monitorId', query.monitorId);

    const qs = params.toString();
    return apiRequest<PagedResult<IncidentResponse>>(
      `/api/incidents${qs ? `?${qs}` : ''}`,
      { signal },
    );
  },

  listByMonitor(
    monitorId: string,
    page = 1,
    pageSize = 10,
    status?: string,
    signal?: AbortSignal,
  ) {
    const params = new URLSearchParams({
      page: String(page),
      pageSize: String(pageSize),
    });
    if (status) params.set('status', status);

    return apiRequest<PagedResult<IncidentResponse>>(
      `/api/monitors/${monitorId}/incidents?${params.toString()}`,
      { signal },
    );
  },
};

export const dashboardApi = {
  getSummary(signal?: AbortSignal) {
    return apiRequest<DashboardSummaryResponse>('/api/dashboard/summary', { signal });
  },
};
