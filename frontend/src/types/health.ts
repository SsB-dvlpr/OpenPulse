export type HealthStatusValue = 'Healthy' | 'Degraded' | 'Unhealthy';

export interface HealthCheckItem {
  name: string;
  status: HealthStatusValue;
  durationMs: number;
  description: string | null;
}

export interface ApiHealthResponse {
  status: HealthStatusValue;
  service: string;
  timestampUtc: string;
  totalDurationMs: number;
  checks: HealthCheckItem[];
}
