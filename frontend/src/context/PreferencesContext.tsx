import {
  createContext,
  useCallback,
  useContext,
  useMemo,
  useState,
  type ReactNode,
} from 'react';

export type AutoRefreshSeconds = 0 | 15 | 30 | 60;

interface PreferencesContextValue {
  autoRefreshSeconds: AutoRefreshSeconds;
  refetchInterval: number | false;
  setAutoRefreshSeconds: (seconds: AutoRefreshSeconds) => void;
}

const STORAGE_KEY = 'openpulse_auto_refresh_seconds';
const PreferencesContext = createContext<PreferencesContextValue | null>(null);

function loadStoredRefresh(): AutoRefreshSeconds {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (raw === '0' || raw === '15' || raw === '30' || raw === '60') {
      return Number(raw) as AutoRefreshSeconds;
    }
  } catch {
    // Ignore storage errors
  }
  return 30;
}

export function PreferencesProvider({ children }: { children: ReactNode }) {
  const [autoRefreshSeconds, setSecondsState] = useState<AutoRefreshSeconds>(loadStoredRefresh);

  const setAutoRefreshSeconds = useCallback((seconds: AutoRefreshSeconds) => {
    setSecondsState(seconds);
    try {
      localStorage.setItem(STORAGE_KEY, String(seconds));
    } catch {
      // Ignore storage errors
    }
  }, []);

  const value = useMemo<PreferencesContextValue>(
    () => ({
      autoRefreshSeconds,
      refetchInterval: autoRefreshSeconds === 0 ? false : autoRefreshSeconds * 1000,
      setAutoRefreshSeconds,
    }),
    [autoRefreshSeconds, setAutoRefreshSeconds],
  );

  return (
    <PreferencesContext.Provider value={value}>
      {children}
    </PreferencesContext.Provider>
  );
}

// oxlint-disable-next-line react/only-export-components
export function usePreferences(): PreferencesContextValue {
  const context = useContext(PreferencesContext);
  if (!context) {
    throw new Error('usePreferences must be used within a PreferencesProvider.');
  }
  return context;
}
