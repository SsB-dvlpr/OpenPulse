import { Activity } from 'lucide-react';
import {
  Area,
  AreaChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { useTheme } from '../context/ThemeContext';
import type { MonitorCheckResponse } from '../types/api';
import { formatDateTime, formatShortTime } from '../utils/formatters';

interface LatencyChartProps {
  checks: MonitorCheckResponse[];
}

interface ChartPoint {
  timeLabel: string;
  fullTime: string;
  latencyMs: number;
  statusCode: number | null;
  isUp: boolean;
}

export function LatencyChart({ checks }: LatencyChartProps) {
  const { resolvedTheme } = useTheme();
  const isDark = resolvedTheme === 'dark';

  if (checks.length === 0) {
    return (
      <div className="flex h-60 flex-col items-center justify-center rounded-xl border border-dashed border-slate-200 text-center dark:border-slate-800">
        <Activity className="h-7 w-7 text-slate-400" aria-hidden="true" />
        <p className="mt-2 text-sm font-medium text-slate-700 dark:text-slate-300">
          No latency measurements yet
        </p>
        <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
          Response times will appear here automatically once OpenPulse.Worker completes its first probe.
        </p>
      </div>
    );
  }

  // Checks arrive newest-first from API; reverse for left-to-right chronological timeline.
  const data: ChartPoint[] = [...checks].reverse().map((check) => ({
    timeLabel: formatShortTime(check.checkedAt),
    fullTime: formatDateTime(check.checkedAt),
    latencyMs: check.responseTimeMs,
    statusCode: check.statusCode,
    isUp: check.isUp,
  }));

  const gridColor = isDark ? '#1e293b' : '#e2e8f0';
  const axisColor = isDark ? '#94a3b8' : '#64748b';

  return (
    <div className="h-64 w-full" aria-label="Response time latency chart">
      <ResponsiveContainer width="100%" height="100%">
        <AreaChart data={data} margin={{ top: 8, right: 12, left: 0, bottom: 0 }}>
          <defs>
            <linearGradient id="latencyGradient" x1="0" y1="0" x2="0" y2="1">
              <stop offset="5%" stopColor="#6366f1" stopOpacity={0.35} />
              <stop offset="95%" stopColor="#6366f1" stopOpacity={0.02} />
            </linearGradient>
          </defs>
          <CartesianGrid strokeDasharray="3 3" stroke={gridColor} vertical={false} />
          <XAxis
            dataKey="timeLabel"
            tick={{ fontSize: 11, fill: axisColor }}
            tickLine={false}
            axisLine={{ stroke: gridColor }}
            minTickGap={24}
          />
          <YAxis
            tick={{ fontSize: 11, fill: axisColor }}
            tickLine={false}
            axisLine={false}
            unit=" ms"
            width={62}
          />
          <Tooltip
            content={({ active, payload }) => {
              if (!active || !payload || payload.length === 0) {
                return null;
              }
              const point = payload[0].payload as ChartPoint;
              return (
                <div className="rounded-xl border border-slate-200 bg-white px-3 py-2 text-xs shadow-lg dark:border-slate-700 dark:bg-slate-900">
                  <p className="font-medium text-slate-900 dark:text-slate-100">
                    {point.fullTime}
                  </p>
                  <div className="mt-1 space-y-0.5 text-slate-600 dark:text-slate-300">
                    <p>
                      Latency:{' '}
                      <strong className="font-mono text-indigo-600 dark:text-indigo-400">
                        {point.latencyMs} ms
                      </strong>
                    </p>
                    <p>
                      Status:{' '}
                      <strong className={point.isUp ? 'text-emerald-600 dark:text-emerald-400' : 'text-rose-600 dark:text-rose-400'}>
                        {point.isUp ? 'Up' : 'Down'}
                        {point.statusCode ? ` (HTTP ${point.statusCode})` : ''}
                      </strong>
                    </p>
                  </div>
                </div>
              );
            }}
          />
          <Area
            type="monotone"
            dataKey="latencyMs"
            stroke="#6366f1"
            strokeWidth={2}
            fill="url(#latencyGradient)"
            dot={{ r: 3, fill: '#6366f1', strokeWidth: 0 }}
            activeDot={{ r: 5, fill: '#4f46e5' }}
          />
        </AreaChart>
      </ResponsiveContainer>
    </div>
  );
}
