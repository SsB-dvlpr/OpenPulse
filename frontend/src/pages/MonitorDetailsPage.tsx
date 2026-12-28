import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AlertTriangle,
  ArrowLeft,
  Clock,
  ExternalLink,
  Gauge,
  Pause,
  Pencil,
  Play,
  RefreshCw,
  ShieldCheck,
  Trash2,
} from 'lucide-react';
import { lazy, Suspense, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorBanner } from '../components/ErrorBanner';
import { MethodBadge } from '../components/MethodBadge';
import { Pagination } from '../components/Pagination';
import { SkeletonBox } from '../components/Skeleton';
import { StatusBadge } from '../components/StatusBadge';
import { usePreferences } from '../context/PreferencesContext';
import { incidentsApi } from '../services/dashboardAndIncidentsApi';
import { monitorsApi } from '../services/monitorsApi';
import {
  formatDateTime,
  formatDuration,
  formatLatency,
  formatRelativeTime,
  formatUptime,
} from '../utils/formatters';

const LatencyChart = lazy(() =>
  import('../components/LatencyChart').then(({ LatencyChart }) => ({ default: LatencyChart })),
);
const CHECKS_PAGE_SIZE = 15;
const INCIDENTS_PAGE_SIZE = 10;

export function MonitorDetailsPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { autoRefreshSeconds } = usePreferences();

  const [checksPage, setChecksPage] = useState(1);
  const [checksFilter, setChecksFilter] = useState<'all' | 'up' | 'down'>('all');
  const [incidentsPage, setIncidentsPage] = useState(1);
  const [showDeleteDialog, setShowDeleteDialog] = useState(false);
  const [actionError, setActionError] = useState<unknown>(null);

  const refetchMs = autoRefreshSeconds > 0 ? autoRefreshSeconds * 1000 : false;

  const monitorQuery = useQuery({
    queryKey: ['monitors', id],
    queryFn: ({ signal }) => monitorsApi.getById(id!, signal),
    enabled: Boolean(id),
    refetchInterval: refetchMs,
  });

  // Dedicated latest 30 checks for smooth latency chart visualization
  const chartChecksQuery = useQuery({
    queryKey: ['monitors', id, 'checks', 'chart'],
    queryFn: ({ signal }) =>
      monitorsApi.getChecks(id!, { page: 1, pageSize: 30 }, signal),
    enabled: Boolean(id),
    refetchInterval: refetchMs,
  });

  const checksQuery = useQuery({
    queryKey: ['monitors', id, 'checks', { page: checksPage, filter: checksFilter }],
    queryFn: ({ signal }) =>
      monitorsApi.getChecks(
        id!,
        {
          page: checksPage,
          pageSize: CHECKS_PAGE_SIZE,
          isUp: checksFilter === 'all' ? undefined : checksFilter === 'up',
        },
        signal,
      ),
    enabled: Boolean(id),
    refetchInterval: refetchMs,
  });

  const incidentsQuery = useQuery({
    queryKey: ['monitors', id, 'incidents', { page: incidentsPage }],
    queryFn: ({ signal }) =>
      incidentsApi.listByMonitor(id!, incidentsPage, INCIDENTS_PAGE_SIZE, undefined, signal),
    enabled: Boolean(id),
    refetchInterval: refetchMs,
  });

  const refreshAll = async () => {
    await Promise.all([
      monitorQuery.refetch(),
      chartChecksQuery.refetch(),
      checksQuery.refetch(),
      incidentsQuery.refetch(),
    ]);
  };

  const toggleMutation = useMutation({
    mutationFn: (currentlyActive: boolean) =>
      currentlyActive ? monitorsApi.pause(id!) : monitorsApi.resume(id!),
    onSuccess: async () => {
      setActionError(null);
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['monitors'] }),
        queryClient.invalidateQueries({ queryKey: ['monitors', id] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ]);
    },
    onError: (err) => setActionError(err),
  });

  const deleteMutation = useMutation({
    mutationFn: () => monitorsApi.delete(id!),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['monitors'] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ]);
      navigate('/monitors', { replace: true });
    },
    onError: (err) => {
      setActionError(err);
      setShowDeleteDialog(false);
    },
  });

  const monitor = monitorQuery.data;
  const isRefreshing =
    monitorQuery.isFetching || checksQuery.isFetching || incidentsQuery.isFetching;

  return (
    <div className="space-y-6">
      <div>
        <Link
          to="/monitors"
          className="inline-flex items-center gap-1.5 text-xs font-medium text-slate-500 hover:text-indigo-600 dark:text-slate-400 dark:hover:text-indigo-400"
        >
          <ArrowLeft className="h-3.5 w-3.5" aria-hidden="true" />
          Back to Monitors
        </Link>
      </div>

      {monitorQuery.error && <ErrorBanner error={monitorQuery.error} />}
      {actionError !== null && <ErrorBanner error={actionError} />}

      {monitorQuery.isLoading ? (
        <div className="space-y-4">
          <SkeletonBox className="h-28 rounded-2xl" />
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <SkeletonBox className="h-24 rounded-2xl" />
            <SkeletonBox className="h-24 rounded-2xl" />
            <SkeletonBox className="h-24 rounded-2xl" />
            <SkeletonBox className="h-24 rounded-2xl" />
          </div>
          <SkeletonBox className="h-72 rounded-2xl" />
        </div>
      ) : monitor ? (
        <>
          <section className="rounded-2xl border border-slate-200 bg-white p-6 shadow-2xs dark:border-slate-800 dark:bg-slate-900">
            <div className="flex flex-wrap items-start justify-between gap-4">
              <div className="min-w-0 space-y-2">
                <div className="flex flex-wrap items-center gap-2.5">
                  <h1 className="text-2xl font-bold tracking-tight">{monitor.name}</h1>
                  <StatusBadge status={monitor.status} />
                  <MethodBadge method={monitor.httpMethod} />
                </div>

                <a
                  href={monitor.url}
                  target="_blank"
                  rel="noreferrer"
                  className="inline-flex max-w-full items-center gap-1.5 break-all font-mono text-sm text-indigo-600 hover:underline dark:text-indigo-400"
                >
                  <span>{monitor.url}</span>
                  <ExternalLink className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                </a>

                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Checked every <strong className="font-mono">{monitor.intervalSeconds}s</strong> ·
                  Timeout <strong className="font-mono">{monitor.timeoutSeconds}s</strong> · Last
                  checked {formatRelativeTime(monitor.lastCheckedAt)} · Next check{' '}
                  {monitor.isActive ? formatRelativeTime(monitor.nextCheckAt) : 'Paused'}
                </p>
              </div>

              <div className="flex flex-wrap items-center gap-2">
                <button
                  type="button"
                  onClick={() => void refreshAll()}
                  disabled={isRefreshing}
                  className="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 px-3 py-2 text-xs font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-50 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
                >
                  <RefreshCw
                    className={`h-3.5 w-3.5 ${isRefreshing ? 'animate-spin' : ''}`}
                    aria-hidden="true"
                  />
                  Refresh
                </button>

                <button
                  type="button"
                  disabled={toggleMutation.isPending}
                  onClick={() => toggleMutation.mutate(monitor.isActive)}
                  className="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 px-3 py-2 text-xs font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-50 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
                >
                  {monitor.isActive ? (
                    <>
                      <Pause className="h-3.5 w-3.5" aria-hidden="true" />
                      Pause
                    </>
                  ) : (
                    <>
                      <Play className="h-3.5 w-3.5" aria-hidden="true" />
                      Resume
                    </>
                  )}
                </button>

                <Link
                  to={`/monitors/${monitor.id}/edit`}
                  className="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 px-3 py-2 text-xs font-medium text-slate-700 hover:bg-slate-100 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
                >
                  <Pencil className="h-3.5 w-3.5" aria-hidden="true" />
                  Edit
                </Link>

                <button
                  type="button"
                  onClick={() => setShowDeleteDialog(true)}
                  className="inline-flex items-center gap-1.5 rounded-xl border border-rose-200 px-3 py-2 text-xs font-medium text-rose-600 hover:bg-rose-50 dark:border-rose-900/60 dark:text-rose-400 dark:hover:bg-rose-950/60"
                >
                  <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
                  Delete
                </button>
              </div>
            </div>
          </section>

          <section className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <MetricTile
              label="24h Uptime"
              value={formatUptime(monitor.uptime24hPercent)}
              hint="HTTP 2xx availability"
              icon={ShieldCheck}
            />
            <MetricTile
              label="24h Avg Latency"
              value={formatLatency(monitor.averageResponseTime24hMs)}
              hint="Mean round-trip time"
              icon={Gauge}
            />
            <MetricTile
              label="Consecutive Failures"
              value={`${monitor.consecutiveFailures} / 3`}
              hint="Incident threshold is 3"
              icon={AlertTriangle}
            />
            <MetricTile
              label="Incident Status"
              value={monitor.hasOpenIncident ? 'Open Incident' : 'Healthy'}
              hint={
                monitor.hasOpenIncident
                  ? 'Auto-resolves on next 2xx check'
                  : 'No active incident'
              }
              icon={Clock}
            />
          </section>

          <section className="rounded-2xl border border-slate-200 bg-white p-5 dark:border-slate-800 dark:bg-slate-900">
            <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 className="text-base font-semibold">Response Time Trend</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Latency (ms) across the most recent 30 checks
                </p>
              </div>
            </div>

            {chartChecksQuery.isLoading ? (
              <SkeletonBox className="h-64 w-full" />
            ) : chartChecksQuery.error ? (
              <ErrorBanner error={chartChecksQuery.error} />
            ) : (
              <Suspense fallback={<SkeletonBox className="h-64 w-full" />}>
                <LatencyChart checks={chartChecksQuery.data?.items ?? []} />
              </Suspense>
            )}
          </section>

          <section className="overflow-hidden rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-200 px-5 py-4 dark:border-slate-800">
              <div>
                <h2 className="text-base font-semibold">Check History</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Individual HTTP probe outcomes recorded in PostgreSQL
                </p>
              </div>

              <div className="flex items-center gap-1.5" role="group" aria-label="Filter check history">
                {(['all', 'up', 'down'] as const).map((option) => (
                  <button
                    key={option}
                    type="button"
                    onClick={() => {
                      setChecksFilter(option);
                      setChecksPage(1);
                    }}
                    className={`rounded-lg px-2.5 py-1 text-xs font-medium capitalize transition ${
                      checksFilter === option
                        ? 'bg-indigo-600 text-white'
                        : 'bg-slate-100 text-slate-600 hover:bg-slate-200 dark:bg-slate-800 dark:text-slate-300 dark:hover:bg-slate-700'
                    }`}
                  >
                    {option}
                  </button>
                ))}
              </div>
            </div>

            {checksQuery.error ? (
              <div className="p-5">
                <ErrorBanner error={checksQuery.error} />
              </div>
            ) : checksQuery.isLoading ? (
              <div className="space-y-2.5 p-5">
                {Array.from({ length: 5 }).map((_, i) => (
                  <SkeletonBox key={i} className="h-10 w-full" />
                ))}
              </div>
            ) : !checksQuery.data || checksQuery.data.items.length === 0 ? (
              <div className="px-5 py-10 text-center text-sm text-slate-500 dark:text-slate-400">
                No check records match this filter yet.
              </div>
            ) : (
              <>
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead className="border-b border-slate-200 bg-slate-50/70 text-xs uppercase text-slate-500 dark:border-slate-800 dark:bg-slate-950/40 dark:text-slate-400">
                      <tr>
                        <th className="px-5 py-3 font-medium">Timestamp</th>
                        <th className="px-3 py-3 font-medium">Status</th>
                        <th className="px-3 py-3 font-medium">HTTP Code</th>
                        <th className="px-3 py-3 font-medium">Latency</th>
                        <th className="px-5 py-3 font-medium">Error Details</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-200 dark:divide-slate-800">
                      {checksQuery.data.items.map((check) => (
                        <tr
                          key={check.id}
                          className="hover:bg-slate-50/80 dark:hover:bg-slate-800/40"
                        >
                          <td className="whitespace-nowrap px-5 py-3 text-xs text-slate-600 dark:text-slate-300">
                            {formatDateTime(check.checkedAt)}
                          </td>
                          <td className="px-3 py-3">
                            <StatusBadge status={check.isUp ? 'Up' : 'Down'} />
                          </td>
                          <td className="px-3 py-3 font-mono text-xs text-slate-700 dark:text-slate-200">
                            {check.statusCode ?? '—'}
                          </td>
                          <td className="px-3 py-3 font-mono text-xs text-slate-700 dark:text-slate-200">
                            {formatLatency(check.responseTimeMs)}
                          </td>
                          <td className="max-w-md truncate px-5 py-3 text-xs text-rose-600 dark:text-rose-400">
                            {check.errorMessage ?? (
                              <span className="text-slate-400">—</span>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>

                <Pagination
                  page={checksQuery.data.page}
                  totalPages={checksQuery.data.totalPages}
                  totalCount={checksQuery.data.totalCount}
                  onPageChange={setChecksPage}
                />
              </>
            )}
          </section>

          <section className="overflow-hidden rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
            <div className="border-b border-slate-200 px-5 py-4 dark:border-slate-800">
              <h2 className="text-base font-semibold">Incident History</h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                Downtime events opened after 3 consecutive failed probes
              </p>
            </div>

            {incidentsQuery.error ? (
              <div className="p-5">
                <ErrorBanner error={incidentsQuery.error} />
              </div>
            ) : incidentsQuery.isLoading ? (
              <div className="space-y-2.5 p-5">
                <SkeletonBox className="h-12 w-full" />
                <SkeletonBox className="h-12 w-full" />
              </div>
            ) : !incidentsQuery.data || incidentsQuery.data.items.length === 0 ? (
              <div className="px-5 py-10 text-center text-sm text-slate-500 dark:text-slate-400">
                No incidents have occurred for this monitor.
              </div>
            ) : (
              <>
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead className="border-b border-slate-200 bg-slate-50/70 text-xs uppercase text-slate-500 dark:border-slate-800 dark:bg-slate-950/40 dark:text-slate-400">
                      <tr>
                        <th className="px-5 py-3 font-medium">Status</th>
                        <th className="px-3 py-3 font-medium">Started</th>
                        <th className="px-3 py-3 font-medium">Resolved</th>
                        <th className="px-3 py-3 font-medium">Duration</th>
                        <th className="px-3 py-3 font-medium">Failures</th>
                        <th className="px-5 py-3 font-medium">Initial Cause</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-200 dark:divide-slate-800">
                      {incidentsQuery.data.items.map((incident) => (
                        <tr
                          key={incident.id}
                          className="hover:bg-slate-50/80 dark:hover:bg-slate-800/40"
                        >
                          <td className="px-5 py-3">
                            <StatusBadge status={incident.status} />
                          </td>
                          <td className="whitespace-nowrap px-3 py-3 text-xs text-slate-600 dark:text-slate-300">
                            {formatDateTime(incident.startedAt)}
                          </td>
                          <td className="whitespace-nowrap px-3 py-3 text-xs text-slate-600 dark:text-slate-300">
                            {incident.resolvedAt ? formatDateTime(incident.resolvedAt) : 'Ongoing'}
                          </td>
                          <td className="px-3 py-3 font-mono text-xs">
                            {formatDuration(incident.durationSeconds)}
                          </td>
                          <td className="px-3 py-3 font-mono text-xs">{incident.failureCount}</td>
                          <td className="max-w-sm truncate px-5 py-3 text-xs text-slate-600 dark:text-slate-400">
                            {incident.initialError ?? '—'}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>

                <Pagination
                  page={incidentsQuery.data.page}
                  totalPages={incidentsQuery.data.totalPages}
                  totalCount={incidentsQuery.data.totalCount}
                  onPageChange={setIncidentsPage}
                />
              </>
            )}
          </section>

          <ConfirmDialog
            isOpen={showDeleteDialog}
            title="Delete monitor?"
            description={`Are you sure you want to permanently delete "${monitor.name}"? All check history and incident records will be removed.`}
            confirmLabel="Delete Monitor"
            isLoading={deleteMutation.isPending}
            onCancel={() => setShowDeleteDialog(false)}
            onConfirm={() => deleteMutation.mutate()}
          />
        </>
      ) : null}
    </div>
  );
}

function MetricTile({
  label,
  value,
  hint,
  icon: Icon,
}: {
  label: string;
  value: string;
  hint: string;
  icon: typeof Gauge;
}) {
  return (
    <div className="rounded-2xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900">
      <div className="flex items-center justify-between text-xs font-medium text-slate-500 dark:text-slate-400">
        <span>{label}</span>
        <Icon className="h-4 w-4 text-indigo-500" aria-hidden="true" />
      </div>
      <p className="mt-2 text-xl font-bold tracking-tight">{value}</p>
      <p className="mt-1 text-[11px] text-slate-500 dark:text-slate-400">{hint}</p>
    </div>
  );
}
