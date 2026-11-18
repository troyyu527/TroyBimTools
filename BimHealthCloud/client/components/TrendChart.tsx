/**
 * The model's score over its scans (F7): one line, a dot per scan (hover for the value), a table view.
 * One series, so the title names it; desktop scans (F10) are hollow dots, with a key when there are any.
 */
import { useEffect, useRef, useState } from 'react';
import type { TrendPoint } from '../services/dashboard.ts';

/** Drawn at its box's real width (text stays 11 px); this width until it is measured. */
const DEFAULT_W = 560;
const H = 170;
const PAD = { left: 36, right: 12, top: 12, bottom: 24 };

export function TrendChart({ points }: { points: TrendPoint[] }) {
  const [hover, setHover] = useState<number | null>(null);
  const [asTable, setAsTable] = useState(false);
  const [W, setW] = useState(DEFAULT_W);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!box.current || typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(([entry]) => setW(Math.max(240, Math.round(entry.contentRect.width))));
    observer.observe(box.current);
    return () => observer.disconnect();
  }, [asTable]);
  if (points.length === 0) {
    return null;
  }

  const lo = Math.max(0, Math.floor(Math.min(...points.map((p) => p.score)) / 10) * 10 - 10);
  const x = (i: number) => (points.length === 1 ? (PAD.left + W - PAD.right) / 2 : PAD.left + (i * (W - PAD.left - PAD.right)) / (points.length - 1));
  const y = (score: number) => PAD.top + ((100 - score) * (H - PAD.top - PAD.bottom)) / (100 - lo);
  const oneDay = new Date(points[0].at).toDateString() === new Date(points[points.length - 1].at).toDateString();
  const date = (p: TrendPoint) => new Date(p.at).toLocaleString('en-US', oneDay ? { hour: 'numeric', minute: '2-digit' } : { month: 'short', day: 'numeric' });
  const shown = hover === null ? null : points[hover];

  return (
    <section className="card trend" aria-label="Score trend">
      <header className="card-head">
        <h2>Score trend</h2>
        <button type="button" className="link" onClick={() => setAsTable(!asTable)}>{asTable ? 'Show chart' : 'Show as table'}</button>
      </header>
      {asTable ? (
        <table className="plain">
          <thead><tr><th>Scan</th><th>Date</th><th>Source</th><th>Score</th></tr></thead>
          <tbody>
            {points.map((p) => (
              <tr key={p.scanId}><td>{p.scanId}</td><td>{new Date(p.at).toLocaleString('en-US')}</td><td>{p.source}</td><td>{p.score.toFixed(1)}</td></tr>
            ))}
          </tbody>
        </table>
      ) : (
        <div className="trend-plot" ref={box}>
          <svg width={W} height={H} viewBox={`0 0 ${W} ${H}`} role="img" aria-label={`Score over ${points.length} scans, latest ${points[points.length - 1].score.toFixed(1)}`}>
            {[lo, (lo + 100) / 2, 100].map((v) => (
              <g key={v}>
                <line className="grid" x1={PAD.left} x2={W - PAD.right} y1={y(v)} y2={y(v)} />
                <text className="axis" x={PAD.left - 6} y={y(v) + 4} textAnchor="end">{v}</text>
              </g>
            ))}
            <polyline className="trend-line" points={points.map((p, i) => `${x(i)},${y(p.score)}`).join(' ')} />
            {points.map((p, i) => (
              <g key={p.scanId} onMouseEnter={() => setHover(i)} onMouseLeave={() => setHover(null)}>
                <circle className="hit" cx={x(i)} cy={y(p.score)} r={12} />
                <circle className={`dot ${p.source}`} cx={x(i)} cy={y(p.score)} r={hover === i ? 6 : 4} />
                {(i === 0 || i === points.length - 1) && <text className="axis" x={x(i)} y={H - 6} textAnchor="middle">{date(p)}</text>}
              </g>
            ))}
          </svg>
          {points.some((p) => p.source === 'desktop') && (
            <p className="facts trend-key"><span aria-hidden="true">●</span> cloud scan · <span aria-hidden="true">○</span> desktop scan (imported)</p>
          )}
          {shown && (
            <div className="tooltip" style={{
              left: x(hover!), top: y(shown.score),
              // keep it inside the box near either end
              transform: `translate(${x(hover!) > W * 0.7 ? '-100%' : x(hover!) < W * 0.3 ? '0' : '-50%'}, -130%)`,
            }}>
              <strong>{shown.score.toFixed(1)}</strong> · {new Date(shown.at).toLocaleString('en-US')} · {shown.source}
            </div>
          )}
        </div>
      )}
    </section>
  );
}
