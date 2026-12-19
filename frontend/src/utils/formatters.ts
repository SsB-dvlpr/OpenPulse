export function formatUptime(percent: number | null | undefined): string {
  if (percent === null || percent === undefined || Number.isNaN(percent)) {
    return '—';
  }
  return `${percent.toFixed(2)}%`;
}

export function formatLatency(ms: number | null | undefined): string {
  if (ms === null || ms === undefined || Number.isNaN(ms)) {
    return '—';
  }
  return `${Math.round(ms)} ms`;
}

export function formatDateTime(iso: string | null | undefined): string {
  if (!iso) {
    return '—';
  }
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return '—';
  }
  return new Intl.DateTimeFormat(undefined, {
    dateStyle: 'medium',
    timeStyle: 'medium',
  }).format(date);
}

export function formatShortTime(iso: string): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return '';
  }
  return new Intl.DateTimeFormat(undefined, {
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  }).format(date);
}

export function formatRelativeTime(iso: string | null | undefined): string {
  if (!iso) {
    return 'Never';
  }
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return '—';
  }
  const diffSeconds = Math.round((Date.now() - date.getTime()) / 1000);
  if (Math.abs(diffSeconds) < 10) {
    return 'just now';
  }
  if (diffSeconds < 0) {
    const ahead = Math.abs(diffSeconds);
    if (ahead < 60) return `in ${ahead}s`;
    if (ahead < 3600) return `in ${Math.round(ahead / 60)}m`;
    return `in ${Math.round(ahead / 3600)}h`;
  }
  if (diffSeconds < 60) return `${diffSeconds}s ago`;
  if (diffSeconds < 3600) return `${Math.floor(diffSeconds / 60)}m ago`;
  if (diffSeconds < 86400) return `${Math.floor(diffSeconds / 3600)}h ago`;
  return `${Math.floor(diffSeconds / 86400)}d ago`;
}

export function formatDuration(seconds: number | null | undefined): string {
  if (seconds === null || seconds === undefined || seconds < 0 || Number.isNaN(seconds)) {
    return 'Ongoing';
  }
  if (seconds < 60) {
    return `${seconds}s`;
  }
  const mins = Math.floor(seconds / 60);
  const secs = seconds % 60;
  if (mins < 60) {
    return secs > 0 ? `${mins}m ${secs}s` : `${mins}m`;
  }
  const hours = Math.floor(mins / 60);
  const remMins = mins % 60;
  return remMins > 0 ? `${hours}h ${remMins}m` : `${hours}h`;
}

export interface MonitorFormValues {
  name: string;
  url: string;
  httpMethod: 'GET' | 'HEAD';
  intervalSeconds: number;
  timeoutSeconds: number;
}

export type MonitorFormErrors = Partial<Record<keyof MonitorFormValues, string>>;

export function validateMonitorForm(values: MonitorFormValues): MonitorFormErrors {
  const errors: MonitorFormErrors = {};

  const trimmedName = values.name.trim();
  if (!trimmedName) {
    errors.name = 'Monitor name is required.';
  } else if (trimmedName.length > 120) {
    errors.name = 'Monitor name cannot exceed 120 characters.';
  }

  const trimmedUrl = values.url.trim();
  if (!trimmedUrl) {
    errors.url = 'Target URL is required.';
  } else if (trimmedUrl.length > 2048) {
    errors.url = 'Target URL cannot exceed 2048 characters.';
  } else {
    try {
      const parsed = new URL(trimmedUrl);
      if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
        errors.url = 'Only http:// and https:// URLs are supported.';
      }
    } catch {
      errors.url = 'Please enter a valid absolute URL (e.g., https://api.example.com/health).';
    }
  }

  if (values.httpMethod !== 'GET' && values.httpMethod !== 'HEAD') {
    errors.httpMethod = 'Only GET and HEAD HTTP methods are supported.';
  }

  if (
    !Number.isInteger(values.intervalSeconds) ||
    values.intervalSeconds < 60 ||
    values.intervalSeconds > 86400
  ) {
    errors.intervalSeconds = 'Check interval must be between 60 and 86,400 seconds.';
  }

  if (
    !Number.isInteger(values.timeoutSeconds) ||
    values.timeoutSeconds < 1 ||
    values.timeoutSeconds > 30
  ) {
    errors.timeoutSeconds = 'Timeout must be between 1 and 30 seconds.';
  }

  return errors;
}
