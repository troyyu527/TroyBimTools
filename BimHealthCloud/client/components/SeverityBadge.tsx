/** A severity as icon + word + color: never color alone. */
import type { Severity } from '../../shared/scanResult.ts';
import { SEVERITY_STYLE } from '../services/dashboard.ts';

export function SeverityBadge({ severity, count }: { severity: Severity; count?: number }) {
  const style = SEVERITY_STYLE[severity];
  return (
    <span className={`sev sev-${severity}`}>
      <span className="sev-icon" aria-hidden="true" style={{ color: style.color }}>{style.icon}</span>
      {count === undefined ? style.label : `${count.toLocaleString('en-US')} ${style.label.toLowerCase()}`}
    </span>
  );
}
