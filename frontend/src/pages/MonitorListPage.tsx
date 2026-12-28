import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Eye,
  Pause,
  Pencil,
  Play,
  Plus,
  Radio,
  Search,
  Trash2,
} from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorBanner } from '../components/ErrorBanner';
import { MethodBadge } from '../components/MethodBadge';
import { Pagination } from '../components/Pagination';
import { SkeletonBox } from '../components/Skeleton';
import { StatusBadge } from '../components/StatusBadge';
import { usePreferences } from '../context/PreferencesContext';
import { monitorsApi } from '../services/monitorsApi';
import type { MonitorResponse, MonitorStatus } from '../types/api';
import { formatRelativeTime } from '../utils/formatters';

const PAGE_SIZE = 10;

export function MonitorListPage() {
  const { refetchInterval } = usePreferences();
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<MonitorStatus | ''>('');
  const [monitorToDelete, setMonitorToDelete] = useState<MonitorResponse | null>(null);
  const [actionError, setActionError] = useState<unknown>(null);

  const { data, isLoading, error } = useQuery({
    queryKey: ['monitors', { page, pageSize: PAGE_SIZE, search, status: statusFilter }],
    refetchInterval,
    queryFn: ({ signal }) =>
      monitorsApi.list(
        {
          page,
          pageSize: PAGE_SIZE,
          search: search || undefined,
          status: statusFilter || undefined,
        },
        signal,
      ),
  });

  const invalidateAll = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['monitors'] }),
      queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
    ]);
  };

  const pauseMutation = useMutation({
    mutationFn: (id: string) => monitorsApi.pause(id),
    onSuccess: async () => {
      setActionError(null);
      await invalidateAll();
    },
    onError: (err) => setActionError(err),
  });

  const resumeMutation = useMutation({
    mutationFn: (id: string) => monitorsApi.resume(id),
    onSuccess: async () => {
      setActionError(null);
      await invalidateAll();
    },
    onError: (err) => setActionError(err),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: string) => monitorsApi.delete(id),
    onSuccess: async () => {
      setActionError(null);
      setMonitorToDelete(null);
      await invalidateAll();
    },
    onError: (err) => {
      setActionError(err);
      setMonitorToDelete(null);
    },
  });

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold tracking-tight">Monitors</h1>
          <p className="mt-1 text-sm text-slate-600 dark:text-slate-400">
            Manage your tracked HTTP &amp; HTTPS endpoints, intervals, and active status.
          </p>
        </div>

        <Link
          to="/monitors/new"
          className="inline-flex items-center gap-2 rounded-xl bg-indigo-600 px-4 py-2 text-sm font-semibold text-white shadow-xs hover:bg-indigo-500"
        >
          <Plus className="h-4 w-4" aria-hidden="true" />
          Add Monitor
        </Link>
      </div>

      <div className="flex flex-wrap items-center gap-3 rounded-2xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900">
        <div className="relative min-w-[220px] flex-1">
          <Search
            className="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
            aria-hidden="true"
          />
          <input
            type="search"
            aria-label="Search monitors by name or URL"
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
            placeholder="Search by monitor name or URL..."
            className="w-full rounded-xl border border-slate-200 bg-slate-50 py-2 pr-3 pl-9 text-sm focus:border-indigo-500 focus:bg-white focus:ring-2 focus:ring-indigo-500/20 focus:outline-none dark:border-slate-700 dark:bg-slate-950 dark:focus:bg-slate-950"
          />
        </div>

        <div className="flex items-center gap-2">
          <label
            htmlFor="status-filter"
            className="text-xs font-medium text-slate-600 dark:text-slate-400"
          >
            Status
          </label>
          <select
            id="status-filter"
            value={statusFilter}
            onChange={(e) => {
              setStatusFilter(e.target.value as MonitorStatus | '');
              setPage(1);
            }}
            className="rounded-xl border border-slate-200 bg-slate-50 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none dark:border-slate-700 dark:bg-slate-950"
          >
            <option value="">All statuses</option>
            <option value="Up">Up</option>
            <option value="Down">Down</option>
            <option value="Pending">Pending</option>
            <option value="Paused">Paused</option>
          </select>
        </div>
      </div>

      {error && <ErrorBanner error={error} />}
      {actionError !== null && <ErrorBanner error={actionError} />}

      <div className="overflow-hidden rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
        {isLoading ? (
          <div className="space-y-3 p-5">
            {Array.from({ length: 4 }).map((_, idx) => (
              <SkeletonBox key={idx} className="h-14 w-full" />
            ))}
          </div>
        ) : !data || data.items.length === 0 ? (
          <div className="flex flex-col items-center justify-center px-6 py-14 text-center">
            <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-slate-100 text-slate-400 dark:bg-slate-800">
              <Radio className="h-6 w-6" aria-hidden="true" />
            </div>
            <h2 className="mt-3 text-base font-semibold">
              {search || statusFilter ? 'No matching monitors' : 'No monitors yet'}
            </h2>
            <p className="mt-1 max-w-sm text-sm text-slate-500 dark:text-slate-400">
              {search || statusFilter
                ? 'Try clearing your search or status filter.'
                : 'Create your first monitor to begin tracking uptime and latency.'}
            </p>
            {!search && !statusFilter && (
              <Link
                to="/monitors/new"
                className="mt-5 inline-flex items-center gap-2 rounded-xl bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-500"
              >
                <Plus className="h-4 w-4" aria-hidden="true" />
                Add Monitor
              </Link>
            )}
          </div>
        ) : (
          <>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="border-b border-slate-200 bg-slate-50/70 text-xs uppercase text-slate-500 dark:border-slate-800 dark:bg-slate-950/40 dark:text-slate-400">
                  <tr>
                    <th className="px-5 py-3.5 font-medium">Monitor</th>
                    <th className="px-3 py-3.5 font-medium">Method</th>
                    <th className="px-3 py-3.5 font-medium">Status</th>
                    <th className="px-3 py-3.5 font-medium">Schedule</th>
                    <th className="px-3 py-3.5 font-medium">Last Checked</th>
                    <th className="px-5 py-3.5 text-right font-medium">Actions</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-200 dark:divide-slate-800">
                  {data.items.map((monitor) => {
                    const isMutating =
                      (pauseMutation.isPending && pauseMutation.variables === monitor.id) ||
                      (resumeMutation.isPending && resumeMutation.variables === monitor.id);

                    return (
                      <tr
                        key={monitor.id}
                        className="hover:bg-slate-50/80 dark:hover:bg-slate-800/40"
                      >
                        <td className="max-w-xs px-5 py-3.5">
                          <Link
                            to={`/monitors/${monitor.id}`}
                            className="block truncate font-semibold hover:text-indigo-600 dark:hover:text-indigo-400"
                          >
                            {monitor.name}
                          </Link>
                          <p className="truncate font-mono text-xs text-slate-500 dark:text-slate-400">
                            {monitor.url}
                          </p>
                        </td>
                        <td className="px-3 py-3.5">
                          <MethodBadge method={monitor.httpMethod} />
                        </td>
                        <td className="px-3 py-3.5">
                          <StatusBadge status={monitor.status} />
                        </td>
                        <td className="px-3 py-3.5 text-xs text-slate-600 dark:text-slate-300">
                          Every <span className="font-mono">{monitor.intervalSeconds}s</span>
                          <span className="block text-[11px] text-slate-400">
                            Timeout {monitor.timeoutSeconds}s
                          </span>
                        </td>
                        <td className="px-3 py-3.5 text-xs text-slate-500 dark:text-slate-400">
                          {formatRelativeTime(monitor.lastCheckedAt)}
                        </td>
                        <td className="px-5 py-3.5">
                          <div className="flex items-center justify-end gap-1.5">
                            <button
                              type="button"
                              disabled={isMutating}
                              onClick={() =>
                                monitor.isActive
                                  ? pauseMutation.mutate(monitor.id)
                                  : resumeMutation.mutate(monitor.id)
                              }
                              title={monitor.isActive ? 'Pause monitor' : 'Resume monitor'}
                              aria-label={
                                monitor.isActive
                                  ? `Pause ${monitor.name}`
                                  : `Resume ${monitor.name}`
                              }
                              className="rounded-lg border border-slate-200 p-1.5 text-slate-600 hover:bg-slate-100 disabled:opacity-40 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
                            >
                              {monitor.isActive ? (
                                <Pause className="h-4 w-4" aria-hidden="true" />
                              ) : (
                                <Play className="h-4 w-4" aria-hidden="true" />
                              )}
                            </button>

                            <Link
                              to={`/monitors/${monitor.id}`}
                              title="View details"
                              aria-label={`View details for ${monitor.name}`}
                              className="rounded-lg border border-slate-200 p-1.5 text-slate-600 hover:bg-slate-100 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
                            >
                              <Eye className="h-4 w-4" aria-hidden="true" />
                            </Link>

                            <Link
                              to={`/monitors/${monitor.id}/edit`}
                              title="Edit monitor"
                              aria-label={`Edit ${monitor.name}`}
                              className="rounded-lg border border-slate-200 p-1.5 text-slate-600 hover:bg-slate-100 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
                            >
                              <Pencil className="h-4 w-4" aria-hidden="true" />
                            </Link>

                            <button
                              type="button"
                              onClick={() => setMonitorToDelete(monitor)}
                              title="Delete monitor"
                              aria-label={`Delete ${monitor.name}`}
                              className="rounded-lg border border-rose-200 p-1.5 text-rose-600 hover:bg-rose-50 dark:border-rose-900/60 dark:text-rose-400 dark:hover:bg-rose-950/60"
                            >
                              <Trash2 className="h-4 w-4" aria-hidden="true" />
                            </button>
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            <Pagination
              page={data.page}
              totalPages={data.totalPages}
              totalCount={data.totalCount}
              onPageChange={setPage}
            />
          </>
        )}
      </div>

      <ConfirmDialog
        isOpen={monitorToDelete !== null}
        title="Delete monitor?"
        description={
          monitorToDelete
            ? `Are you sure you want to permanently delete "${monitorToDelete.name}"? All check history and incident records for this monitor will be removed.`
            : ''
        }
        confirmLabel="Delete Monitor"
        isLoading={deleteMutation.isPending}
        onCancel={() => setMonitorToDelete(null)}
        onConfirm={() => {
          if (monitorToDelete) {
            deleteMutation.mutate(monitorToDelete.id);
          }
        }}
      />
    </div>
  );
}
