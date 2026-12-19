import { ShieldAlert } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import type { HttpMethodType } from '../types/api';
import {
  validateMonitorForm,
  type MonitorFormErrors,
  type MonitorFormValues,
} from '../utils/formatters';
import { ApiError } from '../utils/problemDetails';
import { ErrorBanner } from './ErrorBanner';

interface MonitorFormProps {
  initialValues?: MonitorFormValues;
  submitLabel: string;
  cancelTo: string;
  isSubmitting: boolean;
  serverError: unknown;
  onSubmit: (values: MonitorFormValues) => Promise<void> | void;
}

const DEFAULT_VALUES: MonitorFormValues = {
  name: '',
  url: 'https://',
  httpMethod: 'GET',
  intervalSeconds: 60,
  timeoutSeconds: 10,
};

const INTERVAL_PRESETS = [
  { label: '1 min (60s)', value: 60 },
  { label: '5 min (300s)', value: 300 },
  { label: '10 min (600s)', value: 600 },
  { label: '30 min (1800s)', value: 1800 },
];

export function MonitorForm({
  initialValues = DEFAULT_VALUES,
  submitLabel,
  cancelTo,
  isSubmitting,
  serverError,
  onSubmit,
}: MonitorFormProps) {
  const [name, setName] = useState(initialValues.name);
  const [url, setUrl] = useState(initialValues.url);
  const [httpMethod, setHttpMethod] = useState<HttpMethodType>(initialValues.httpMethod);
  const [intervalSeconds, setIntervalSeconds] = useState(String(initialValues.intervalSeconds));
  const [timeoutSeconds, setTimeoutSeconds] = useState(String(initialValues.timeoutSeconds));
  const [clientErrors, setClientErrors] = useState<MonitorFormErrors>({});

  const apiError = serverError instanceof ApiError ? serverError : null;

  function fieldError(field: keyof MonitorFormValues): string | undefined {
    return clientErrors[field] ?? apiError?.getFieldError(field);
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();

    const parsedValues: MonitorFormValues = {
      name: name.trim(),
      url: url.trim(),
      httpMethod,
      intervalSeconds: Number(intervalSeconds),
      timeoutSeconds: Number(timeoutSeconds),
    };

    const validationErrors = validateMonitorForm(parsedValues);
    setClientErrors(validationErrors);
    if (Object.keys(validationErrors).length > 0) {
      return;
    }

    await onSubmit(parsedValues);
  }

  return (
    <form onSubmit={handleSubmit} noValidate className="space-y-6">
      {serverError !== null && serverError !== undefined && (
        <ErrorBanner error={serverError} />
      )}

      <div>
        <label
          htmlFor="monitor-name"
          className="block text-sm font-medium text-slate-700 dark:text-slate-300"
        >
          Monitor Name
        </label>
        <input
          id="monitor-name"
          name="name"
          type="text"
          value={name}
          onChange={(e) => setName(e.target.value)}
          placeholder="e.g., Production Payments API"
          maxLength={120}
          required
          aria-invalid={Boolean(fieldError('name'))}
          className="mt-1.5 block w-full rounded-xl border border-slate-300 bg-white px-3.5 py-2.5 text-sm shadow-xs focus:border-indigo-500 focus:ring-2 focus:ring-indigo-500/20 focus:outline-none dark:border-slate-700 dark:bg-slate-950"
        />
        {fieldError('name') && (
          <p className="mt-1.5 text-xs font-medium text-rose-600 dark:text-rose-400">
            {fieldError('name')}
          </p>
        )}
      </div>

      <div>
        <label
          htmlFor="monitor-url"
          className="block text-sm font-medium text-slate-700 dark:text-slate-300"
        >
          Target URL
        </label>
        <input
          id="monitor-url"
          name="url"
          type="url"
          value={url}
          onChange={(e) => setUrl(e.target.value)}
          placeholder="https://api.example.com/health"
          maxLength={2048}
          required
          aria-invalid={Boolean(fieldError('url'))}
          className="mt-1.5 block w-full rounded-xl border border-slate-300 bg-white px-3.5 py-2.5 font-mono text-sm shadow-xs focus:border-indigo-500 focus:ring-2 focus:ring-indigo-500/20 focus:outline-none dark:border-slate-700 dark:bg-slate-950"
        />
        {fieldError('url') && (
          <p className="mt-1.5 text-xs font-medium text-rose-600 dark:text-rose-400">
            {fieldError('url')}
          </p>
        )}
        <div className="mt-2 flex items-start gap-2 rounded-lg bg-slate-100 px-3 py-2 text-xs text-slate-600 dark:bg-slate-800/70 dark:text-slate-400">
          <ShieldAlert className="mt-0.5 h-3.5 w-3.5 shrink-0 text-indigo-500" aria-hidden="true" />
          <span>
            Only public <code className="font-mono">http://</code> and{' '}
            <code className="font-mono">https://</code> endpoints are allowed.{' '}
            <code className="font-mono">localhost</code>, private network IPs, and cloud metadata addresses are blocked by SSRF defense-in-depth.
          </span>
        </div>
      </div>

      <div className="grid gap-6 sm:grid-cols-3">
        <div>
          <span className="block text-sm font-medium text-slate-700 dark:text-slate-300">
            HTTP Method
          </span>
          <div className="mt-1.5 grid grid-cols-2 gap-2" role="radiogroup" aria-label="HTTP Method">
            {(['GET', 'HEAD'] as const).map((method) => {
              const selected = httpMethod === method;
              return (
                <button
                  key={method}
                  type="button"
                  role="radio"
                  aria-checked={selected}
                  onClick={() => setHttpMethod(method)}
                  className={`rounded-xl border px-3 py-2.5 font-mono text-xs font-semibold transition ${
                    selected
                      ? 'border-indigo-600 bg-indigo-600 text-white shadow-xs'
                      : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-300 dark:hover:bg-slate-800'
                  }`}
                >
                  {method}
                </button>
              );
            })}
          </div>
          {fieldError('httpMethod') && (
            <p className="mt-1.5 text-xs font-medium text-rose-600 dark:text-rose-400">
              {fieldError('httpMethod')}
            </p>
          )}
        </div>

        <div>
          <label
            htmlFor="monitor-interval"
            className="block text-sm font-medium text-slate-700 dark:text-slate-300"
          >
            Check Interval (seconds)
          </label>
          <input
            id="monitor-interval"
            name="intervalSeconds"
            type="number"
            min={60}
            max={86400}
            value={intervalSeconds}
            onChange={(e) => setIntervalSeconds(e.target.value)}
            required
            aria-invalid={Boolean(fieldError('intervalSeconds'))}
            className="mt-1.5 block w-full rounded-xl border border-slate-300 bg-white px-3.5 py-2.5 font-mono text-sm shadow-xs focus:border-indigo-500 focus:ring-2 focus:ring-indigo-500/20 focus:outline-none dark:border-slate-700 dark:bg-slate-950"
          />
          {fieldError('intervalSeconds') && (
            <p className="mt-1.5 text-xs font-medium text-rose-600 dark:text-rose-400">
              {fieldError('intervalSeconds')}
            </p>
          )}
          <div className="mt-2 flex flex-wrap gap-1.5">
            {INTERVAL_PRESETS.map((preset) => (
              <button
                key={preset.value}
                type="button"
                onClick={() => setIntervalSeconds(String(preset.value))}
                className={`rounded-md px-2 py-0.5 text-[11px] font-medium transition ${
                  Number(intervalSeconds) === preset.value
                    ? 'bg-indigo-500/15 text-indigo-700 dark:text-indigo-300'
                    : 'bg-slate-100 text-slate-600 hover:bg-slate-200 dark:bg-slate-800 dark:text-slate-400 dark:hover:bg-slate-700'
                }`}
              >
                {preset.label}
              </button>
            ))}
          </div>
        </div>

        <div>
          <label
            htmlFor="monitor-timeout"
            className="block text-sm font-medium text-slate-700 dark:text-slate-300"
          >
            Timeout (seconds)
          </label>
          <input
            id="monitor-timeout"
            name="timeoutSeconds"
            type="number"
            min={1}
            max={30}
            value={timeoutSeconds}
            onChange={(e) => setTimeoutSeconds(e.target.value)}
            required
            aria-invalid={Boolean(fieldError('timeoutSeconds'))}
            className="mt-1.5 block w-full rounded-xl border border-slate-300 bg-white px-3.5 py-2.5 font-mono text-sm shadow-xs focus:border-indigo-500 focus:ring-2 focus:ring-indigo-500/20 focus:outline-none dark:border-slate-700 dark:bg-slate-950"
          />
          {fieldError('timeoutSeconds') && (
            <p className="mt-1.5 text-xs font-medium text-rose-600 dark:text-rose-400">
              {fieldError('timeoutSeconds')}
            </p>
          )}
          <p className="mt-1.5 text-xs text-slate-500 dark:text-slate-400">
            Default 10s (min 1s, max 30s).
          </p>
        </div>
      </div>

      <div className="flex items-center justify-end gap-3 border-t border-slate-200 pt-5 dark:border-slate-800">
        <Link
          to={cancelTo}
          className="rounded-xl border border-slate-200 px-4 py-2.5 text-sm font-medium text-slate-700 hover:bg-slate-100 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
        >
          Cancel
        </Link>
        <button
          type="submit"
          disabled={isSubmitting}
          className="rounded-xl bg-indigo-600 px-5 py-2.5 text-sm font-semibold text-white shadow-xs hover:bg-indigo-500 disabled:opacity-50"
        >
          {isSubmitting ? 'Saving...' : submitLabel}
        </button>
      </div>
    </form>
  );
}
