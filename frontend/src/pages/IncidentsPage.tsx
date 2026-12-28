import { useQuery } from '@tanstack/react-query';
import { AlertTriangle } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ErrorBanner } from '../components/ErrorBanner';
import { Pagination } from '../components/Pagination';
import { SkeletonBox } from '../components/Skeleton';
import { StatusBadge } from '../components/StatusBadge';
import { usePreferences } from '../context/PreferencesContext';
import { incidentsApi } from '../services/dashboardAndIncidentsApi';
import type { IncidentStatus } from '../types/api';
import { formatDateTime, formatDuration } from '../utils/formatters';

const PAGE_SIZE = 15;

export function IncidentsPage() {
  const { refetchInterval } = usePreferences();
  const [page, setPage] = useState(1);
  const [statusFilter, setStatusFilter] = useState<IncidentStatus | ''>('');

  const { data, isLoading, error } = useQuery({
    queryKey: ['incidents', { page, pageSize: PAGE_SIZE, status: statusFilter }],
    refetchInterval,
    queryFn: ({ signal }) =>
      incidentsApi.list(
        {
          page,
          pageSize: PAGE_SIZE,
          status: statusFilter || undefined,
        },
        signal,
      ),
  });

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold tracking-tight">Incidents</h1>
          <p className="mt-1 text-sm text-slate-600 dark:text-slate-400">
            Track downtime events triggered after 3 consecutive failed checks and automatic recoveries.
          </p>
        </div>

        <div className="flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white p-1 dark:border-slate-800 dark:bg-slate-900">
          {(
            [
              { label: 'All', value: '' },
              { label: 'Open', value: 'Open' },
              { label: 'Resolved', value: 'Resolved' },
            ] as const
          ).map((option) => (
            <button
              key={option.label}
              type="button"
              onClick={() => {
                setStatusFilter(option.value);
                setPage(1);
              }}
              className={`rounded-lg px-3 py-1.5 text-xs font-medium transition ${
                statusFilter === option.value
                  ? 'bg-indigo-600 text-white'
                  : 'text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-slate-800'
              }`}
            >
              {option.label}
            </button>
          ))}
        </div>
      </div>

      {error && <ErrorBanner error={error} />}

      <div className="overflow-hidden rounded-2xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-slate-900">
        {isLoading ? (
          <div className="space-y-3 p-5">
            {Array.from({ length: 4 }).map((_, idx) => (
              <SkeletonBox key={idx} className="h-12 w-full" />
            ))}
          </div>
        ) : !data || data.items.length === 0 ? (
          <div className="flex flex-col items-center justify-center px-6 py-14 text-center">
            <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-emerald-500/12 text-emerald-600 dark:text-emerald-400">
              <AlertTriangle className="h-6 w-6" aria-hidden="true" />
            </div>
            <h2 className="mt-3 text-base font-semibold">No incidents found</h2>
            <p className="mt-1 max-w-sm text-sm text-slate-500 dark:text-slate-400">
              {statusFilter
                ? `No ${statusFilter.toLowerCase()} incidents match your current filter.`
                : 'None of your monitored endpoints have triggered an incident.'}
            </p>
          </div>
        ) : (
          <>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="border-b border-slate-200 bg-slate-50/70 text-xs uppercase text-slate-500 dark:border-slate-800 dark:bg-slate-950/40 dark:text-slate-400">
                  <tr>
                    <th className="px-5 py-3.5 font-medium">Status</th>
                    <th className="px-3 py-3.5 font-medium">Monitor</th>
                    <th className="px-3 py-3.5 font-medium">Started</th>
                    <th className="px-3 py-3.5 font-medium">Resolved</th>
                    <th className="px-3 py-3.5 font-medium">Duration</th>
                    <th className="px-3 py-3.5 font-medium">Failures</th>
                    <th className="px-5 py-3.5 font-medium">Initial Cause</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-200 dark:divide-slate-800">
                  {data.items.map((incident) => (
                    <tr
                      key={incident.id}
                      className="hover:bg-slate-50/80 dark:hover:bg-slate-800/40"
                    >
                      <td className="px-5 py-3.5">
                        <StatusBadge status={incident.status} />
                      </td>
                      <td className="px-3 py-3.5 font-medium">
                        <Link
                          to={`/monitors/${incident.monitorId}`}
                          className="hover:text-indigo-600 dark:hover:text-indigo-400"
                        >
                          {incident.monitorName}
                        </Link>
                      </td>
                      <td className="whitespace-nowrap px-3 py-3.5 text-xs text-slate-600 dark:text-slate-300">
                        {formatDateTime(incident.startedAt)}
                      </td>
                      <td className="whitespace-nowrap px-3 py-3.5 text-xs text-slate-600 dark:text-slate-300">
                        {incident.resolvedAt ? formatDateTime(incident.resolvedAt) : 'Ongoing'}
                      </td>
                      <td className="px-3 py-3.5 font-mono text-xs">
                        {formatDuration(incident.durationSeconds)}
                      </td>
                      <td className="px-3 py-3.5 font-mono text-xs">{incident.failureCount}</td>
                      <td className="max-w-sm truncate px-5 py-3.5 text-xs text-slate-600 dark:text-slate-400">
                        {incident.initialError ?? '—'}
                      </td>
                    </tr>
                  ))}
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
    </div>
  );
}
