import { Bell, Monitor, Moon, RefreshCw, Sun } from 'lucide-react';
import {
  usePreferences,
  type AutoRefreshSeconds,
} from '../context/PreferencesContext';
import { useTheme, type ThemePreference } from '../context/ThemeContext';

const THEME_OPTIONS: Array<{
  value: ThemePreference;
  label: string;
  description: string;
  icon: typeof Sun;
}> = [
  {
    value: 'light',
    label: 'Light',
    description: 'High-contrast light workspace',
    icon: Sun,
  },
  {
    value: 'dark',
    label: 'Dark',
    description: 'Low-glare dark observability UI',
    icon: Moon,
  },
  {
    value: 'system',
    label: 'System',
    description: 'Match your OS appearance automatically',
    icon: Monitor,
  },
];

const REFRESH_OPTIONS: Array<{ value: AutoRefreshSeconds; label: string }> = [
  { value: 0, label: 'Off (manual only)' },
  { value: 15, label: 'Every 15 seconds' },
  { value: 30, label: 'Every 30 seconds (default)' },
  { value: 60, label: 'Every 60 seconds' },
];

export function SettingsPage() {
  const { theme, setTheme } = useTheme();
  const { autoRefreshSeconds, setAutoRefreshSeconds } = usePreferences();

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <div>
        <h1 className="text-2xl font-bold tracking-tight">Settings</h1>
        <p className="mt-1 text-sm text-slate-600 dark:text-slate-400">
          Customize your OpenPulse V2 appearance and live polling preferences.
        </p>
      </div>

      <section className="rounded-2xl border border-slate-200 bg-white p-6 dark:border-slate-800 dark:bg-slate-900">
        <h2 className="text-base font-semibold">Appearance</h2>
        <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
          Saved locally in your browser and applied immediately across all views.
        </p>

        <div className="mt-4 grid gap-3 sm:grid-cols-3" role="radiogroup" aria-label="Theme">
          {THEME_OPTIONS.map((option) => {
            const Icon = option.icon;
            const selected = theme === option.value;
            return (
              <button
                key={option.value}
                type="button"
                role="radio"
                aria-checked={selected}
                onClick={() => setTheme(option.value)}
                className={`flex flex-col items-start rounded-xl border p-4 text-left transition ${
                  selected
                    ? 'border-indigo-600 bg-indigo-500/8 ring-1 ring-indigo-600 dark:bg-indigo-500/12'
                    : 'border-slate-200 hover:bg-slate-50 dark:border-slate-800 dark:hover:bg-slate-800/60'
                }`}
              >
                <Icon
                  className={`h-5 w-5 ${
                    selected ? 'text-indigo-600 dark:text-indigo-400' : 'text-slate-500'
                  }`}
                  aria-hidden="true"
                />
                <span className="mt-3 text-sm font-semibold">{option.label}</span>
                <span className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                  {option.description}
                </span>
              </button>
            );
          })}
        </div>
      </section>

      <section className="rounded-2xl border border-slate-200 bg-white p-6 dark:border-slate-800 dark:bg-slate-900">
        <div className="flex items-start gap-3">
          <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-indigo-500/12 text-indigo-600 dark:text-indigo-400">
            <RefreshCw className="h-4 w-4" aria-hidden="true" />
          </div>
          <div className="flex-1">
            <h2 className="text-base font-semibold">Auto-Refresh</h2>
            <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
              Update Dashboard, Monitors, Monitor Details and Incidents while the tab is visible.
              Each monitor keeps its own check interval.
            </p>

            <div className="mt-4 max-w-xs">
              <label htmlFor="auto-refresh-select" className="sr-only">
                Auto-refresh interval
              </label>
              <select
                id="auto-refresh-select"
                value={autoRefreshSeconds}
                onChange={(e) =>
                  setAutoRefreshSeconds(Number(e.target.value) as AutoRefreshSeconds)
                }
                className="w-full rounded-xl border border-slate-300 bg-white px-3.5 py-2 text-sm focus:border-indigo-500 focus:outline-none dark:border-slate-700 dark:bg-slate-950"
              >
                {REFRESH_OPTIONS.map((opt) => (
                  <option key={opt.value} value={opt.value}>
                    {opt.label}
                  </option>
                ))}
              </select>
            </div>
          </div>
        </div>
      </section>

      <section className="rounded-2xl border border-indigo-200/80 bg-indigo-50/50 p-6 dark:border-indigo-900/50 dark:bg-indigo-950/25">
        <div className="flex items-start gap-3">
          <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-indigo-600 text-white">
            <Bell className="h-4 w-4" aria-hidden="true" />
          </div>
          <div className="space-y-2">
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-base font-semibold">Notification Channels</h2>
              <span className="rounded-full bg-indigo-500/15 px-2.5 py-0.5 text-[11px] font-semibold text-indigo-700 dark:text-indigo-300">
                v2.1 Roadmap
              </span>
            </div>
            <p className="text-sm text-slate-600 dark:text-slate-300">
              OpenPulse <code className="font-mono text-xs">v2.0.1</code> ships with the
              <code className="mx-1 font-mono text-xs">notification_channels</code> database schema
              and the <code className="font-mono text-xs">INotificationDispatcher</code> extensibility
              boundary (currently logging structured incident lifecycle events).
            </p>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              External alert providers — <strong>Email (SMTP)</strong>, <strong>Discord</strong>,{' '}
              <strong>Telegram</strong>, and custom signed <strong>Webhooks</strong> — are scheduled
              for <code className="font-mono">v2.1</code> without breaking changes to the core engine.
            </p>
          </div>
        </div>
      </section>
    </div>
  );
}
