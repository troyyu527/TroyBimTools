/** This month's paid APS calls, the free units left and the budget (F9). */
import { useEffect, useState } from 'react';
import type { UsageReport } from '../../shared/api.ts';
import { getUsage } from '../services/api.ts';
import type { Loaded } from '../state/useModel.ts';

const API_NAMES = { modelDerivative: 'Model Derivative (translations)', automation: 'Design Automation (checks)' } as const;

export function UsagePage() {
  const [usage, setUsage] = useState<Loaded<UsageReport>>({ kind: 'loading' });
  useEffect(() => {
    let live = true;
    getUsage()
      .then((value) => live && setUsage({ kind: 'ready', value }))
      .catch((error: unknown) => live && setUsage({ kind: 'error', message: (error as Error).message }));
    return () => {
      live = false;
    };
  }, []);

  if (usage.kind === 'loading') return <p role="status">Loading…</p>;
  if (usage.kind === 'error') return <p role="alert">Couldn't read the usage: {usage.message}</p>;
  const u = usage.value;
  return (
    <section className="card">
      <h2>APS usage · {u.month}</h2>
      <p>
        Paid tokens this month: <strong>{u.paidTokens}</strong> of a budget of <strong>{u.budgetTokens}</strong>
        {u.budgetTokens === 0 ? ' (free tier only)' : ''}. Rates checked {u.ratesChecked}.
      </p>
      <table className="plain">
        <thead><tr><th>API</th><th>Used</th><th>Free units (app limit)</th><th>Paid tokens</th></tr></thead>
        <tbody>
          {(['modelDerivative', 'automation'] as const).map((api) => (
            <tr key={api}>
              <td>{API_NAMES[api]}</td>
              <td>{u.apis[api].units} {u.apis[api].unit}{u.apis[api].units === 1 ? '' : 's'}</td>
              <td>{u.apis[api].freeUnits}</td>
              <td>{u.apis[api].paidTokens}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <h3>Calls</h3>
      {u.rows.length === 0 ? <p className="facts">No paid call this month.</p> : (
        <table className="plain">
          <thead><tr><th>When</th><th>API</th><th>Job</th><th>Units</th></tr></thead>
          <tbody>
            {u.rows.map((r) => (
              <tr key={r.id}>
                <td>{new Date(r.at).toLocaleString('en-US')}</td>
                <td>{API_NAMES[r.api]}</td>
                <td>{r.jobId ?? '—'}</td>
                <td>{r.units.toFixed(2)}{r.estimated ? ' (estimate)' : ''}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
