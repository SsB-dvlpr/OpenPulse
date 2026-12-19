import { useMutation, useQueryClient } from '@tanstack/react-query';
import { ArrowLeft } from 'lucide-react';
import { Link, useNavigate } from 'react-router-dom';
import { MonitorForm } from '../components/MonitorForm';
import { monitorsApi } from '../services/monitorsApi';
import type { MonitorFormValues } from '../utils/formatters';

export function CreateMonitorPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const createMutation = useMutation({
    mutationFn: (values: MonitorFormValues) => monitorsApi.create(values),
    onSuccess: async (created) => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['monitors'] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ]);
      navigate(`/monitors/${created.id}`);
    },
  });

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <div>
        <Link
          to="/monitors"
          className="inline-flex items-center gap-1.5 text-xs font-medium text-slate-500 hover:text-indigo-600 dark:text-slate-400 dark:hover:text-indigo-400"
        >
          <ArrowLeft className="h-3.5 w-3.5" aria-hidden="true" />
          Back to Monitors
        </Link>
        <h1 className="mt-2 text-2xl font-bold tracking-tight">Create Monitor</h1>
        <p className="mt-1 text-sm text-slate-600 dark:text-slate-400">
          Configure a new HTTP or HTTPS target. Any 2xx response counts as Up; 3 consecutive failures open an incident.
        </p>
      </div>

      <div className="rounded-2xl border border-slate-200 bg-white p-6 shadow-2xs dark:border-slate-800 dark:bg-slate-900">
        <MonitorForm
          submitLabel="Create Monitor"
          cancelTo="/monitors"
          isSubmitting={createMutation.isPending}
          serverError={createMutation.error}
          onSubmit={(values) => {
            createMutation.mutate(values);
          }}
        />
      </div>
    </div>
  );
}
