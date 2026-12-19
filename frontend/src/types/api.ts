export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

// --- Auth DTOs (matching OpenPulse.Application.Features.Auth.DTOs) ---

export interface RegisterRequest {
  email: string;
  displayName: string;
  password: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface UserProfileResponse {
  id: string;
  email: string;
  displayName: string;
  createdAt: string;
}

export interface AuthResponse {
  accessToken: string;
  expiresInSeconds: number;
  user: UserProfileResponse;
}

// --- Monitor DTOs (matching OpenPulse.Application.Features.Monitors.DTOs) ---

export type HttpMethodType = 'GET' | 'HEAD';
export type MonitorStatus = 'Pending' | 'Up' | 'Down' | 'Paused';

export interface CreateMonitorRequest {
  name: string;
  url: string;
  httpMethod: HttpMethodType;
  intervalSeconds: number;
  timeoutSeconds: number;
}

export interface UpdateMonitorRequest {
  name: string;
  url: string;
  httpMethod: HttpMethodType;
  intervalSeconds: number;
  timeoutSeconds: number;
}

export interface MonitorListQuery {
  page?: number;
  pageSize?: number;
  status?: MonitorStatus | '';
  isActive?: boolean;
  search?: string;
}

export interface MonitorResponse {
  id: string;
  name: string;
  url: string;
  httpMethod: HttpMethodType;
  intervalSeconds: number;
  timeoutSeconds: number;
  status: MonitorStatus;
  isActive: boolean;
  consecutiveFailures: number;
  lastCheckedAt: string | null;
  nextCheckAt: string;
  createdAt: string;
  updatedAt: string;
}

export interface MonitorDetailResponse {
  id: string;
  name: string;
  url: string;
  httpMethod: HttpMethodType;
  intervalSeconds: number;
  timeoutSeconds: number;
  status: MonitorStatus;
  isActive: boolean;
  consecutiveFailures: number;
  lastCheckedAt: string | null;
  nextCheckAt: string;
  uptime24hPercent: number | null;
  averageResponseTime24hMs: number | null;
  hasOpenIncident: boolean;
  createdAt: string;
  updatedAt: string;
}

// --- MonitorCheck DTOs ---

export interface MonitorCheckResponse {
  id: number;
  monitorId: string;
  isUp: boolean;
  statusCode: number | null;
  responseTimeMs: number;
  errorMessage: string | null;
  checkedAt: string;
}

export interface MonitorCheckHistoryQuery {
  page?: number;
  pageSize?: number;
  from?: string;
  to?: string;
  isUp?: boolean;
}

// --- Incident DTOs ---

export type IncidentStatus = 'Open' | 'Resolved';

export interface IncidentResponse {
  id: string;
  monitorId: string;
  monitorName: string;
  status: IncidentStatus;
  startedAt: string;
  resolvedAt: string | null;
  durationSeconds: number | null;
  failureCount: number;
  initialError: string | null;
}

export interface IncidentListQuery {
  page?: number;
  pageSize?: number;
  status?: IncidentStatus | '';
  monitorId?: string;
}

// --- Dashboard Summary DTOs ---

export interface RecentMonitorCheckResponse {
  id: number;
  monitorId: string;
  monitorName: string;
  isUp: boolean;
  statusCode: number | null;
  responseTimeMs: number;
  errorMessage: string | null;
  checkedAt: string;
}

export interface DashboardSummaryResponse {
  totalMonitors: number;
  activeMonitors: number;
  upCount: number;
  downCount: number;
  pausedCount: number;
  pendingCount: number;
  activeIncidentsCount: number;
  uptime24hPercent: number | null;
  averageResponseTime24hMs: number | null;
  recentChecks: RecentMonitorCheckResponse[];
  recentIncidents: IncidentResponse[];
}
