import type { HttpMethodType } from '../types/api';

export function MethodBadge({ method }: { method: HttpMethodType }) {
  const style =
    method === 'GET'
      ? 'bg-sky-500/12 text-sky-700 ring-sky-500/30 dark:text-sky-300'
      : 'bg-violet-500/12 text-violet-700 ring-violet-500/30 dark:text-violet-300';

  return (
    <span
      className={`inline-flex items-center rounded px-2 py-0.5 font-mono text-[11px] font-semibold ring-1 ring-inset ${style}`}
    >
      {method}
    </span>
  );
}
