import { Calendar, LogOut, Mail, Shield, User } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ErrorBanner } from '../components/ErrorBanner';
import { useAuth } from '../context/AuthContext';
import { formatDateTime } from '../utils/formatters';

export function ProfilePage() {
  const { user, logout, refreshProfile } = useAuth();
  const navigate = useNavigate();
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [error, setError] = useState<unknown>(null);

  async function handleRefresh() {
    setIsRefreshing(true);
    setError(null);
    try {
      await refreshProfile();
    } catch (err) {
      setError(err);
    } finally {
      setIsRefreshing(false);
    }
  }

  async function handleSignOut() {
    setError(null);
    try {
      await logout();
      navigate('/login', { replace: true });
    } catch (err) {
      setError(err);
    }
  }

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold tracking-tight">Profile</h1>
          <p className="mt-1 text-sm text-slate-600 dark:text-slate-400">
            Your authenticated OpenPulse account details from <code className="font-mono text-xs">/api/auth/me</code>.
          </p>
        </div>

        <button
          type="button"
          onClick={() => void handleRefresh()}
          disabled={isRefreshing}
          className="rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-medium text-slate-700 hover:bg-slate-100 disabled:opacity-50 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:bg-slate-800"
        >
          {isRefreshing ? 'Refreshing...' : 'Sync Profile'}
        </button>
      </div>

      {error !== null && <ErrorBanner error={error} />}

      {user && (
        <section className="rounded-2xl border border-slate-200 bg-white p-6 dark:border-slate-800 dark:bg-slate-900">
          <div className="flex items-center gap-4 border-b border-slate-200 pb-6 dark:border-slate-800">
            <div className="flex h-14 w-14 items-center justify-center rounded-2xl bg-indigo-600 text-xl font-bold text-white">
              {user.displayName.charAt(0).toUpperCase()}
            </div>
            <div>
              <h2 className="text-lg font-semibold">{user.displayName}</h2>
              <p className="text-sm text-slate-500 dark:text-slate-400">{user.email}</p>
            </div>
          </div>

          <dl className="mt-6 grid gap-4 sm:grid-cols-2">
            <ProfileRow icon={User} label="Display Name" value={user.displayName} />
            <ProfileRow icon={Mail} label="Email Address" value={user.email} />
            <ProfileRow
              icon={Calendar}
              label="Member Since"
              value={formatDateTime(user.createdAt)}
            />
            <ProfileRow icon={Shield} label="User ID (UUID)" value={user.id} mono />
          </dl>

          <div className="mt-6 flex items-center justify-between border-t border-slate-200 pt-5 dark:border-slate-800">
            <p className="text-xs text-slate-500 dark:text-slate-400">
              All monitors, check records, and incidents are strictly isolated to your User ID.
            </p>
            <button
              type="button"
              onClick={() => void handleSignOut()}
              className="inline-flex items-center gap-2 rounded-xl border border-rose-200 bg-rose-50 px-4 py-2 text-sm font-semibold text-rose-700 hover:bg-rose-100 dark:border-rose-900/60 dark:bg-rose-950/50 dark:text-rose-300 dark:hover:bg-rose-950"
            >
              <LogOut className="h-4 w-4" aria-hidden="true" />
              Sign out
            </button>
          </div>
        </section>
      )}
    </div>
  );
}

function ProfileRow({
  icon: Icon,
  label,
  value,
  mono = false,
}: {
  icon: typeof User;
  label: string;
  value: string;
  mono?: boolean;
}) {
  return (
    <div className="rounded-xl border border-slate-200/80 bg-slate-50/60 p-3.5 dark:border-slate-800 dark:bg-slate-950/50">
      <dt className="flex items-center gap-1.5 text-xs font-medium text-slate-500 dark:text-slate-400">
        <Icon className="h-3.5 w-3.5" aria-hidden="true" />
        {label}
      </dt>
      <dd
        className={`mt-1.5 break-all text-sm font-medium text-slate-900 dark:text-slate-100 ${
          mono ? 'font-mono text-xs' : ''
        }`}
      >
        {value}
      </dd>
    </div>
  );
}
