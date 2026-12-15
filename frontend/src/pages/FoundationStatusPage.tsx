import { useEffect, useState } from 'react';
import { StatusBadge } from '../components/StatusBadge';
import { fetchApiHealth, getApiBaseUrl } from '../services/healthService';
import type { ApiHealthResponse } from '../types/health';

export function FoundationStatusPage() {
  const [health, setHealth] = useState<ApiHealthResponse | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [refreshCount, setRefreshCount] = useState(0);

  useEffect(() => {
    const controller = new AbortController();

    fetchApiHealth(controller.signal)
      .then((result) => {
        setHealth(result);
        setErrorMessage(null);
        setIsLoading(false);
      })
      .catch((error: unknown) => {
        if (controller.signal.aborted) {
          return;
        }

        setHealth(null);
        setErrorMessage(
          error instanceof Error
            ? error.message
            : 'Unable to reach OpenPulse.Api health endpoint.',
        );
        setIsLoading(false);
      });

    return () => controller.abort();
  }, [refreshCount]);

  function handleRefresh() {
    setIsLoading(true);
    setErrorMessage(null);
    setRefreshCount((count) => count + 1);
  }

  const overallBadge = isLoading
    ? 'Checking'
    : health
      ? health.status
      : 'Offline';

  return (
    <section className="space-y-8">
      <div className="space-y-3">
        <p className="text-xs font-semibold tracking-wider text-indigo-600 uppercase dark:text-indigo-400">
          Self-Hosted API Monitoring Platform
        </p>
        <h1 className="text-3xl font-bold tracking-tight sm:text-4xl">
          OpenPulse V2 — Project Foundation Ready
        </h1>
        <p className="max-w-2xl text-sm leading-relaxed text-slate-600 dark:text-slate-400">
          Stage 2 workspace scaffolding is active. The modular .NET 10 backend,
          PostgreSQL Docker foundation, independent background worker, and React +
          TypeScript frontend shell are ready for feature development starting in Stage 3.
        </p>
      </div>

      <div className="rounded-2xl border border-slate-200 bg-white p-6 shadow-sm dark:border-slate-800 dark:bg-slate-900">
        <div className="flex flex-wrap items-center justify-between gap-4 border-b border-slate-200 pb-4 dark:border-slate-800">
          <div>
            <h2 className="text-base font-semibold">Live API Health Probe</h2>
            <p className="mt-0.5 font-mono text-xs text-slate-500 dark:text-slate-400">
              GET {getApiBaseUrl()}/health
            </p>
          </div>

          <div className="flex items-center gap-3">
            <StatusBadge status={overallBadge} />
            <button
              type="button"
              onClick={handleRefresh}
              disabled={isLoading}
              className="rounded-lg bg-indigo-600 px-3 py-1.5 text-xs font-medium text-white hover:bg-indigo-500 disabled:opacity-50"
            >
              {isLoading ? 'Checking...' : 'Refresh'}
            </button>
          </div>
        </div>

        <div className="pt-4">
          {errorMessage && (
            <div className="rounded-xl border border-slate-200 bg-slate-50 p-4 text-sm text-slate-700 dark:border-slate-800 dark:bg-slate-950 dark:text-slate-300">
              <p className="font-medium">API is currently unreachable from the browser.</p>
              <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
                Start PostgreSQL (<code className="font-mono">docker compose up -d</code>) and run{' '}
                <code className="font-mono">dotnet run --project src/OpenPulse.Api</code>, then click Refresh.
              </p>
              <p className="mt-2 font-mono text-xs text-rose-600 dark:text-rose-400">
                {errorMessage}
              </p>
            </div>
          )}

          {health && (
            <div className="space-y-4">
              <div className="grid gap-3 sm:grid-cols-2">
                {health.checks.map((check) => (
                  <div
                    key={check.name}
                    className="flex items-start justify-between rounded-xl border border-slate-200 bg-slate-50 p-4 dark:border-slate-800 dark:bg-slate-950"
                  >
                    <div className="space-y-1">
                      <p className="font-mono text-sm font-semibold">{check.name}</p>
                      <p className="text-xs text-slate-500 dark:text-slate-400">
                        {check.description ?? 'Check completed.'}
                      </p>
                    </div>
                    <div className="flex flex-col items-end gap-1">
                      <StatusBadge status={check.status} />
                      <span className="font-mono text-xs text-slate-400">
                        {check.durationMs.toFixed(1)} ms
                      </span>
                    </div>
                  </div>
                ))}
              </div>

              <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-slate-500 dark:text-slate-400">
                <span>
                  Service: <strong className="font-mono">{health.service}</strong>
                </span>
                <span>
                  Checked UTC:{' '}
                  <strong className="font-mono">
                    {new Date(health.timestampUtc).toISOString()}
                  </strong>
                </span>
              </div>
            </div>
          )}
        </div>
      </div>
    </section>
  );
}
