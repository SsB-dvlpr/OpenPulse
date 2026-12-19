import { useQuery } from '@tanstack/react-query';
import {
  Activity,
  AlertTriangle,
  ArrowRight,
  CheckCircle2,
  Gauge,
  Plus,
  Radio,
  RefreshCw,
  ShieldCheck,
  XCircle,
} from 'lucide-react';
import { Link } from 'react-router-dom';
import { ErrorBanner } from '../components/ErrorBanner';
import { SkeletonBox } from '../components/Skeleton';
import { StatusBadge } from '../components/StatusBadge';
import { usePreferences } from '../context/PreferencesContext';
import { dashboardApi } from '../services/dashboardAndIncidentsApi';
import {
  formatDuration,
  formatLatency,
  formatRelativeTime,
  formatUptime,
} from '../utils/formatters';

export function DashboardPage() {
  const { autoRefreshSeconds } = usePreferences();

  const { data, isLoading, isFetching, error, refetch } = useQuery({
    queryKey: ['dashboard', 'summary'],
    queryFn: ({ signal }) => dashboardApi.getSummary(signal),
    refetchInterval: autoRefreshSeconds > 0 ? autoRefreshSeconds * 1000 : false,
  });

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold tracking-tight">Dashboard</h1>
          <p className="mt-1 text-sm text-slate-600 dark:text-slate-400">
            Real-time health overview across your monitored HTTP endpoints.
          </p>
        </div>

        <div className="flex items-center gap-2.5">
          <button
            type="button"
            onClick={() => void refetch()}
            disabled={isFetching}
            className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-sm font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-50 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:bg-slate-800"
          >
            <RefreshCw
              className={`h-4 w-4 ${isFetching ? 'animate-spin' : ''}`}
              aria-hidden="true"
            />
            Refresh
          </button>
          <Link
            to="/monitors/new"
            className="inline-flex items-center gap-2 rounded-xl bg-indigo-600 px-4 py-2 text-sm font-semibold text-white shadow-xs hover:bg-indigo-500"
          >
            <Plus className="h-4 w-4" aria-hidden="true" />
            Add Monitor
          </Link>
        </div>
      </div>

      {error && <ErrorBanner error={error} />}

      {isLoading ? (
        <DashboardSkeleton />
      ) : data ? (
        <>
          <section
            aria-label="Key monitoring metrics"
            className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6"
          >
            <KpiCard
              label="Total Monitors"
              value={String(data.totalMonitors)}
              subtext={`${data.activeMonitors} active · ${data.pausedCount} paused`}
              icon={Radio}
              tone="neutral"
            />
            <KpiCard
              label="Up"
              value={String(data.upCount)}
              subtext={data.pendingCount > 0 ? `${data.pendingCount} pending first check` : 'Responding 2xx'}
              icon={CheckCircle2}
              tone="emerald"
            />
            <KpiCard
              label="Down"
              value={String(data.downCount)}
              subtext={data.downCount === 0 ? 'All active targets healthy' : 'Requires attention'}
              icon={XCircle}
              tone={data.downCount > 0 ? 'rose' : 'neutral'}
            />
            <KpiCard
              label="Active Incidents"
              value={String(data.activeIncidentsCount)}
              subtext="Opens after 3 failures"
              icon={AlertTriangle}
              tone={data.activeIncidentsCount > 0 ? 'rose' : 'neutral'}
            />
            <KpiCard
              label="24h Uptime"
              value={formatUptime(data.uptime24hPercent)}
              subtext={data.uptime24hPercent === null ? 'No checks in last 24h' : 'Rolling 24h average'}
              icon={ShieldCheck}
              tone="indigo"
            />
            <KpiCard
              label="24h Avg Latency"
              value={formatLatency(data.averageResponseTime24hMs)}
              subtext={
                data.averageResponseTime24hMs === null
                  ? 'Awaiting check data'
                  : 'Across all 24h probes'
              }
              icon={Gauge}
              tone="indigo"
            />
          </section>

          {data.totalMonitors === 0 ? (
            <section className="flex flex-col items-center justify-center rounded-2xl border border-dashed border-slate-300 bg-white px-6 py-14 text-center dark:border-slate-700 dark:bg-slate-900/60">
              <div className="flex h-14 w-14 items-center justify-center rounded-2xl bg-indigo-500/12 text-indigo-600 dark:text-indigo-400">
                <Activity className="h-7 w-7" aria-hidden="true" />
              </div>
              <h2 className="mt-4 text-lg font-semibold">No monitors configured yet</h2>
              <p className="mt-1.5 max-w-md text-sm text-slate-600 dark:text-slate-400">
                Add your first public HTTP or HTTPS endpoint to start tracking uptime, response latency, and automated incident alerts.
              </p>
              <Link
                to="/monitors/new"
                className="mt-6 inline-flex items-center gap-2 rounded-xl bg-indigo-600 px-5 py-2.5 text-sm font-semibold text-white shadow-xs hover:bg-indigo-500"
              >
                <Plus className="h-4 w-4" aria-hidden="true" />
                Create your first monitor
              </Link>
            </section>
          ) : (
            <div className="grid gap-6 xl:grid-cols-2">
              <section className="rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
                <div className="flex items-center justify-between border-b border-slate-200 px-5 py-4 dark:border-slate-800">
                  <div>
                    <h2 className="text-base font-semibold">Recent Checks</h2>
                    <p className="text-xs text-slate-500 dark:text-slate-400">
                      Latest probe results executed by OpenPulse.Worker
                    </p>
                  </div>
                  <Link
                    to="/monitors"
                    className="inline-flex items-center gap-1 text-xs font-semibold text-indigo-600 hover:text-indigo-500 dark:text-indigo-400"
                  >
                    View monitors
                    <ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />
                  </Link>
                </div>

                {data.recentChecks.length === 0 ? (
                  <div className="px-5 py-10 text-center text-sm text-slate-500 dark:text-slate-400">
                    No checks recorded yet. Active monitors are checked automatically by the background worker.
                  </div>
                ) : (
                  <div className="overflow-x-auto">
                    <table className="w-full text-left text-sm">
                      <thead className="border-b border-slate-200 bg-slate-50/70 text-xs uppercase text-slate-500 dark:border-slate-800 dark:bg-slate-950/40 dark:text-slate-400">
                        <tr>
                          <th className="px-5 py-3 font-medium">Monitor</th>
                          <th className="px-3 py-3 font-medium">Result</th>
                          <th className="px-3 py-3 font-medium">HTTP</th>
                          <th className="px-3 py-3 font-medium">Latency</th>
                          <th className="px-5 py-3 text-right font-medium">Checked</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-slate-200 dark:divide-slate-800">
                        {data.recentChecks.map((check) => (
                          <tr
                            key={check.id}
                            className="hover:bg-slate-50/80 dark:hover:bg-slate-800/40"
                          >
                            <td className="px-5 py-3 font-medium">
                              <Link
                                to={`/monitors/${check.monitorId}`}
                                className="hover:text-indigo-600 dark:hover:text-indigo-400"
                              >
                                {check.monitorName}
                              </Link>
                            </td>
                            <td className="px-3 py-3">
                              <StatusBadge status={check.isUp ? 'Up' : 'Down'} />
                            </td>
                            <td className="px-3 py-3 font-mono text-xs text-slate-600 dark:text-slate-300">
                              {check.statusCode ?? 'ERR'}
                            </td>
                            <td className="px-3 py-3 font-mono text-xs text-slate-600 dark:text-slate-300">
                              {formatLatency(check.responseTimeMs)}
                            </td>
                            <td className="px-5 py-3 text-right text-xs text-slate-500 dark:text-slate-400">
                              {formatRelativeTime(check.checkedAt)}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </section>

              <section className="rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
                <div className="flex items-center justify-between border-b border-slate-200 px-5 py-4 dark:border-slate-800">
                  <div>
                    <h2 className="text-base font-semibold">Recent Incidents</h2>
                    <p className="text-xs text-slate-500 dark:text-slate-400">
                      Opened after 3 consecutive failures, auto-resolved on recovery
                    </p>
                  </div>
                  <Link
                    to="/incidents"
                    className="inline-flex items-center gap-1 text-xs font-semibold text-indigo-600 hover:text-indigo-500 dark:text-indigo-400"
                  >
                    All incidents
                    <ArrowRight className="h-3.5 w-3.5" aria-hidden="true" />
                  </Link>
                </div>

                {data.recentIncidents.length === 0 ? (
                  <div className="px-5 py-10 text-center text-sm text-slate-500 dark:text-slate-400">
                    No incidents recorded. Everything is running smoothly.
                  </div>
                ) : (
                  <ul className="divide-y divide-slate-200 dark:divide-slate-800">
                    {data.recentIncidents.map((incident) => (
                      <li
                        key={incident.id}
                        className="flex flex-wrap items-center justify-between gap-3 px-5 py-3.5 hover:bg-slate-50/80 dark:hover:bg-slate-800/40"
                      >
                        <div className="min-w-0 space-y-1">
                          <div className="flex items-center gap-2">
                            <StatusBadge status={incident.status} />
                            <Link
                              to={`/monitors/${incident.monitorId}`}
                              className="truncate text-sm font-medium hover:text-indigo-600 dark:hover:text-indigo-400"
                            >
                              {incident.monitorName}
                            </Link>
                          </div>
                          {incident.initialError && (
                            <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                              {incident.initialError}
                            </p>
                          )}
                        </div>

                        <div className="text-right text-xs text-slate-500 dark:text-slate-400">
                          <p className="font-medium text-slate-700 dark:text-slate-300">
                            {formatDuration(incident.durationSeconds)}
                          </p>
                          <p>{formatRelativeTime(incident.startedAt)}</p>
                        </div>
                      </li>
                    ))}
                  </ul>
                )}
              </section>
            </div>
          )}
        </>
      ) : null}
    </div>
  );
}

interface KpiCardProps {
  label: string;
  value: string;
  subtext: string;
  icon: typeof Activity;
  tone: 'neutral' | 'emerald' | 'rose' | 'indigo';
}

const TONE_CLASSES: Record<KpiCardProps['tone'], string> = {
  neutral: 'bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-300',
  emerald: 'bg-emerald-500/12 text-emerald-600 dark:text-emerald-400',
  rose: 'bg-rose-500/12 text-rose-600 dark:text-rose-400',
  indigo: 'bg-indigo-500/12 text-indigo-600 dark:text-indigo-400',
};

function KpiCard({ label, value, subtext, icon: Icon, tone }: KpiCardProps) {
  return (
    <div className="rounded-2xl border border-slate-200 bg-white p-4 shadow-2xs dark:border-slate-800 dark:bg-slate-900">
      <div className="flex items-center justify-between gap-2">
        <span className="text-xs font-medium text-slate-500 dark:text-slate-400">{label}</span>
        <span className={`flex h-7 w-7 items-center justify-center rounded-lg ${TONE_CLASSES[tone]}`}>
          <Icon className="h-4 w-4" aria-hidden="true" />
        </span>
      </div>
      <p className="mt-2.5 text-2xl font-bold tracking-tight">{value}</p>
      <p className="mt-1 truncate text-[11px] text-slate-500 dark:text-slate-400">{subtext}</p>
    </div>
  );
}

function DashboardSkeleton() {
  return (
    <div className="space-y-6">
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6">
        {Array.from({ length: 6 }).map((_, idx) => (
          <div
            key={idx}
            className="rounded-2xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900"
          >
            <SkeletonBox className="h-3.5 w-20" />
            <SkeletonBox className="mt-3 h-7 w-14" />
            <SkeletonBox className="mt-2 h-3 w-28" />
          </div>
        ))}
      </div>
      <div className="grid gap-6 xl:grid-cols-2">
        <SkeletonBox className="h-72 rounded-2xl" />
        <SkeletonBox className="h-72 rounded-2xl" />
      </div>
    </div>
  );
}
