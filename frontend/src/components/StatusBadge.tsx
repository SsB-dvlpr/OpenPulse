import type { HealthStatusValue } from '../types/health';

type BadgeState = HealthStatusValue | 'Checking' | 'Offline';

interface StatusBadgeProps {
  status: BadgeState;
}

const STATUS_STYLES: Record<BadgeState, string> = {
  Healthy:
    'bg-emerald-500/15 text-emerald-700 ring-emerald-500/30 dark:text-emerald-300',
  Degraded:
    'bg-amber-500/15 text-amber-700 ring-amber-500/30 dark:text-amber-300',
  Unhealthy:
    'bg-rose-500/15 text-rose-700 ring-rose-500/30 dark:text-rose-300',
  Checking:
    'bg-sky-500/15 text-sky-700 ring-sky-500/30 dark:text-sky-300',
  Offline:
    'bg-slate-500/15 text-slate-700 ring-slate-500/30 dark:text-slate-300',
};

const DOT_STYLES: Record<BadgeState, string> = {
  Healthy: 'bg-emerald-500',
  Degraded: 'bg-amber-500',
  Unhealthy: 'bg-rose-500',
  Checking: 'bg-sky-500 animate-pulse',
  Offline: 'bg-slate-400',
};

export function StatusBadge({ status }: StatusBadgeProps) {
  return (
    <span
      className={`inline-flex items-center gap-2 rounded-full px-3 py-1 text-xs font-semibold ring-1 ring-inset ${STATUS_STYLES[status]}`}
    >
      <span className={`h-2 w-2 rounded-full ${DOT_STYLES[status]}`} />
      {status}
    </span>
  );
}
