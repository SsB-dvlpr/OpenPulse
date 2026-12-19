import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowLeft } from 'lucide-react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ErrorBanner } from '../components/ErrorBanner';
import { MonitorForm } from '../components/MonitorForm';
import { SkeletonBox } from '../components/Skeleton';
import { monitorsApi } from '../services/monitorsApi';
import type { MonitorFormValues } from '../utils/formatters';

export function EditMonitorPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const { data: monitor, isLoading, error } = useQuery({
    queryKey: ['monitors', id],
    queryFn: ({ signal }) => monitorsApi.getById(id!, signal),
    enabled: Boolean(id),
  });

  const updateMutation = useMutation({
    mutationFn: (values: MonitorFormValues) => monitorsApi.update(id!, values),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['monitors'] }),
        queryClient.invalidateQueries({ queryKey: ['monitors', id] }),
        queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
      ]);
      navigate(`/monitors/${id}`);
    },
  });

  return (
    <div className="mx-auto max-w-3xl space-y-6">
      <div>
        <Link
          to={id ? `/monitors/${id}` : '/monitors'}
          className="inline-flex items-center gap-1.5 text-xs font-medium text-slate-500 hover:text-indigo-600 dark:text-slate-400 dark:hover:text-indigo-400"
        >
          <ArrowLeft className="h-3.5 w-3.5" aria-hidden="true" />
          Back to Monitor Details
        </Link>
        <h1 className="mt-2 text-2xl font-bold tracking-tight">Edit Monitor</h1>
        <p className="mt-1 text-sm text-slate-600 dark:text-slate-400">
          Update the endpoint URL, HTTP method, check interval, or request timeout.
        </p>
      </div>

      {error && <ErrorBanner error={error} />}

      <div className="rounded-2xl border border-slate-200 bg-white p-6 shadow-2xs dark:border-slate-800 dark:bg-slate-900">
        {isLoading ? (
          <div className="space-y-4">
            <SkeletonBox className="h-10 w-full" />
            <SkeletonBox className="h-10 w-full" />
            <div className="grid gap-4 sm:grid-cols-3">
              <SkeletonBox className="h-10 w-full" />
              <SkeletonBox className="h-10 w-full" />
              <SkeletonBox className="h-10 w-full" />
            </div>
          </div>
        ) : monitor ? (
          <MonitorForm
            key={monitor.updatedAt}
            initialValues={{
              name: monitor.name,
              url: monitor.url,
              httpMethod: monitor.httpMethod,
              intervalSeconds: monitor.intervalSeconds,
              timeoutSeconds: monitor.timeoutSeconds,
            }}
            submitLabel="Save Changes"
            cancelTo={`/monitors/${monitor.id}`}
            isSubmitting={updateMutation.isPending}
            serverError={updateMutation.error}
            onSubmit={(values) => {
              updateMutation.mutate(values);
            }}
          />
        ) : null}
      </div>
    </div>
  );
}
