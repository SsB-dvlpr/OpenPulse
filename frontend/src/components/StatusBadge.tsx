import {
  AlertTriangle,
  CheckCircle2,
  Clock,
  PauseCircle,
  XCircle,
} from 'lucide-react';
import type { IncidentStatus, MonitorStatus } from '../types/api';

type AnyStatus = MonitorStatus | IncidentStatus;

interface StatusBadgeProps {
  status: AnyStatus;
}

const BADGE_CONFIG: Record<
  AnyStatus,
  { classes: string; label: string; Icon: typeof CheckCircle2 }
> = {
  Up: {
    classes:
      'bg-emerald-500/12 text-emerald-700 ring-emerald-500/30 dark:bg-emerald-500/15 dark:text-emerald-300',
    label: 'Up',
    Icon: CheckCircle2,
  },
  Down: {
    classes:
      'bg-rose-500/12 text-rose-700 ring-rose-500/30 dark:bg-rose-500/15 dark:text-rose-300',
    label: 'Down',
    Icon: XCircle,
  },
  Paused: {
    classes:
      'bg-slate-500/12 text-slate-700 ring-slate-500/30 dark:bg-slate-500/20 dark:text-slate-300',
    label: 'Paused',
    Icon: PauseCircle,
  },
  Pending: {
    classes:
      'bg-amber-500/12 text-amber-700 ring-amber-500/30 dark:bg-amber-500/15 dark:text-amber-300',
    label: 'Pending',
    Icon: Clock,
  },
  Open: {
    classes:
      'bg-rose-500/12 text-rose-700 ring-rose-500/30 dark:bg-rose-500/15 dark:text-rose-300',
    label: 'Open',
    Icon: AlertTriangle,
  },
  Resolved: {
    classes:
      'bg-emerald-500/12 text-emerald-700 ring-emerald-500/30 dark:bg-emerald-500/15 dark:text-emerald-300',
    label: 'Resolved',
    Icon: CheckCircle2,
  },
};

export function StatusBadge({ status }: StatusBadgeProps) {
  const { classes, label, Icon } = BADGE_CONFIG[status];
  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold ring-1 ring-inset ${classes}`}
    >
      <Icon className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      <span>{label}</span>
    </span>
  );
}
