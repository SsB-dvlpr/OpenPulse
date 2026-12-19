import type {
  CreateMonitorRequest,
  MonitorCheckHistoryQuery,
  MonitorCheckResponse,
  MonitorDetailResponse,
  MonitorListQuery,
  MonitorResponse,
  PagedResult,
  UpdateMonitorRequest,
} from '../types/api';
import { apiRequest } from './apiClient';

export const monitorsApi = {
  list(query: MonitorListQuery = {}, signal?: AbortSignal) {
    const params = new URLSearchParams();
    if (query.page) params.set('page', String(query.page));
    if (query.pageSize) params.set('pageSize', String(query.pageSize));
    if (query.status) params.set('status', query.status);
    if (query.isActive !== undefined) params.set('isActive', String(query.isActive));
    if (query.search?.trim()) params.set('search', query.search.trim());

    const qs = params.toString();
    return apiRequest<PagedResult<MonitorResponse>>(
      `/api/monitors${qs ? `?${qs}` : ''}`,
      { signal },
    );
  },

  getById(id: string, signal?: AbortSignal) {
    return apiRequest<MonitorDetailResponse>(`/api/monitors/${id}`, { signal });
  },

  create(payload: CreateMonitorRequest) {
    return apiRequest<MonitorResponse>('/api/monitors', {
      method: 'POST',
      body: payload,
    });
  },

  update(id: string, payload: UpdateMonitorRequest) {
    return apiRequest<MonitorResponse>(`/api/monitors/${id}`, {
      method: 'PUT',
      body: payload,
    });
  },

  pause(id: string) {
    return apiRequest<MonitorResponse>(`/api/monitors/${id}/pause`, {
      method: 'POST',
    });
  },

  resume(id: string) {
    return apiRequest<MonitorResponse>(`/api/monitors/${id}/resume`, {
      method: 'POST',
    });
  },

  delete(id: string) {
    return apiRequest<void>(`/api/monitors/${id}`, {
      method: 'DELETE',
    });
  },

  getChecks(id: string, query: MonitorCheckHistoryQuery = {}, signal?: AbortSignal) {
    const params = new URLSearchParams();
    if (query.page) params.set('page', String(query.page));
    if (query.pageSize) params.set('pageSize', String(query.pageSize));
    if (query.from) params.set('from', query.from);
    if (query.to) params.set('to', query.to);
    if (query.isUp !== undefined) params.set('isUp', String(query.isUp));

    const qs = params.toString();
    return apiRequest<PagedResult<MonitorCheckResponse>>(
      `/api/monitors/${id}/checks${qs ? `?${qs}` : ''}`,
      { signal },
    );
  },
};
