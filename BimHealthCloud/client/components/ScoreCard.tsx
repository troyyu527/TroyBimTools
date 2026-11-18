/** The latest scan at a glance: score, change against the scan before, counts per severity, facts. */
import type { ScanSummary } from '../../shared/api.ts';
import { SEVERITIES } from '../services/dashboard.ts';
import { SeverityBadge } from './SeverityBadge.tsx';

export function ScoreCard({ scan, change }: { scan: ScanSummary; change: number | null }) {
  return (
    <section className="card score-card" aria-label="Latest scan">
      <div className="score">
        <span className="score-value">{scan.score.toFixed(1)}</span>
        <span className="score-label">score</span>
        {change !== null && (
          <span className={`score-change ${change > 0 ? 'up' : change < 0 ? 'down' : ''}`}>
            {change > 0 ? '▲ +' : change < 0 ? '▼ ' : '■ '}{change.toFixed(1)} since the previous scan
          </span>
        )}
      </div>
      <ul className="counts">
        {SEVERITIES.map((s) => <li key={s}><SeverityBadge severity={s} count={scan.counts[s]} /></li>)}
      </ul>
      <p className="facts">
        {scan.elementCount.toLocaleString('en-US')} elements checked · {scan.ruleSetName} ·{' '}
        {scan.source === 'cloud' ? 'cloud' : 'desktop'} scan of {new Date(scan.startedUtc).toLocaleString('en-US')} ·{' '}
        scan took {(scan.durationMs / 1000).toFixed(1)} s
      </p>
    </section>
  );
}
