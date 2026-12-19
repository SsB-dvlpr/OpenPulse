import { AlertCircle } from 'lucide-react';
import { ApiError } from '../utils/problemDetails';

interface ErrorBannerProps {
  error: unknown;
  className?: string;
}

export function ErrorBanner({ error, className = '' }: ErrorBannerProps) {
  if (!error) {
    return null;
  }

  const apiError = error instanceof ApiError ? error : null;
  const title = apiError?.title ?? 'Something went wrong';
  const detail =
    apiError?.detail && apiError.detail !== title
      ? apiError.detail
      : error instanceof Error && error.message !== title
        ? error.message
        : undefined;

  return (
    <div
      role="alert"
      className={`flex items-start gap-3 rounded-xl border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-800 dark:border-rose-900/60 dark:bg-rose-950/50 dark:text-rose-200 ${className}`}
    >
      <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-rose-600 dark:text-rose-400" aria-hidden="true" />
      <div className="min-w-0 flex-1 space-y-1">
        <p className="font-medium">{title}</p>
        {detail && <p className="text-xs text-rose-700 dark:text-rose-300">{detail}</p>}
        {apiError?.traceId && (
          <p className="font-mono text-[11px] text-rose-500 dark:text-rose-400">
            Trace ID: {apiError.traceId}
          </p>
        )}
      </div>
    </div>
  );
}
