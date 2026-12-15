import { useEffect, useState, type ReactNode } from 'react';

interface FoundationLayoutProps {
  children: ReactNode;
}

export function FoundationLayout({ children }: FoundationLayoutProps) {
  const [isDark, setIsDark] = useState(true);

  useEffect(() => {
    const root = document.documentElement;
    root.classList.toggle('dark', isDark);
  }, [isDark]);

  return (
    <div className="min-h-screen bg-slate-50 text-slate-900 transition-colors dark:bg-slate-950 dark:text-slate-100">
      <header className="border-b border-slate-200 bg-white/80 backdrop-blur dark:border-slate-800 dark:bg-slate-900/70">
        <div className="mx-auto flex max-w-4xl items-center justify-between px-6 py-4">
          <div className="flex items-center gap-3">
            <div className="flex h-8 w-8 items-center justify-center rounded-lg bg-indigo-600 text-sm font-bold text-white">
              OP
            </div>
            <div>
              <span className="text-base font-semibold tracking-tight">OpenPulse V2</span>
              <span className="ml-2 rounded bg-indigo-500/15 px-2 py-0.5 text-xs font-medium text-indigo-600 dark:text-indigo-300">
                Stage 2
              </span>
            </div>
          </div>

          <button
            type="button"
            onClick={() => setIsDark((current) => !current)}
            className="rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-100 dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
          >
            {isDark ? 'Light Mode' : 'Dark Mode'}
          </button>
        </div>
      </header>

      <main className="mx-auto max-w-4xl px-6 py-12">{children}</main>
    </div>
  );
}
