/**
 * The scan's issues (F4): filter by severity, category and text; sort by any column; click a row to show
 * the element in the Viewer. Long lists show the first rows and grow on request.
 */
import { useEffect, useMemo, useRef, useState } from 'react';
import type { Issue, Severity } from '../../shared/scanResult.ts';
import {
  categories, filterIssues, SEVERITIES, sortIssues, type IssueSort, type SortKey,
} from '../services/dashboard.ts';
import { SeverityBadge } from './SeverityBadge.tsx';

export const PAGE_ROWS = 200;

const COLUMNS: { key: SortKey; label: string }[] = [
  { key: 'severity', label: 'Severity' },
  { key: 'category', label: 'Category' },
  { key: 'message', label: 'Issue' },
  { key: 'levelName', label: 'Level' },
  { key: 'ruleId', label: 'Rule' },
  { key: 'elementId', label: 'Element' },
];

export interface IssueTableProps {
  issues: Issue[];
  /** UniqueId of the element shown in the Viewer; its rows are highlighted. */
  selected: string | null;
  onSelect: (issue: Issue) => void;
  /** Elements the Viewer doesn't show (not in a 3D view). */
  unmapped: ReadonlySet<string>;
}

export function IssueTable({ issues, selected, onSelect, unmapped }: IssueTableProps) {
  const [severities, setSeverities] = useState<ReadonlySet<Severity>>(new Set(SEVERITIES));
  const [category, setCategory] = useState('');
  const [text, setText] = useState('');
  const [sort, setSort] = useState<IssueSort>({ key: 'severity', descending: false });
  const [limit, setLimit] = useState(PAGE_ROWS);

  const counts = useMemo(() => Object.fromEntries(SEVERITIES.map((s) => [s, issues.filter((i) => i.severity === s).length])) as Record<Severity, number>, [issues]);
  const categoryList = useMemo(() => categories(issues), [issues]);
  const rows = useMemo(() => sortIssues(filterIssues(issues, { severities, category, text }), sort), [issues, severities, category, text, sort]);

  const toggle = (s: Severity) => {
    const next = new Set(severities);
    if (next.has(s)) next.delete(s); else next.add(s);
    setSeverities(next);
    setLimit(PAGE_ROWS);
  };
  // an element picked in the model: bring its first row into view (when it is in the shown rows)
  const body = useRef<HTMLTableSectionElement>(null);
  useEffect(() => {
    body.current?.querySelector('tr.selected')?.scrollIntoView?.({ block: 'nearest' });
  }, [selected]);

  const sortBy = (key: SortKey) => setSort((now) => ({ key, descending: now.key === key ? !now.descending : false }));

  return (
    <section className="card issues" aria-label="Issues">
      <header className="card-head">
        <h2>Issues</h2>
        <span className="facts">{rows.length.toLocaleString('en-US')} of {issues.length.toLocaleString('en-US')} shown</span>
      </header>
      <div className="filters">
        {SEVERITIES.map((s) => (
          <label key={s} className="toggle">
            <input type="checkbox" checked={severities.has(s)} onChange={() => toggle(s)} />
            <SeverityBadge severity={s} count={counts[s]} />
          </label>
        ))}
        <select aria-label="Category" value={category} onChange={(e) => { setCategory(e.target.value); setLimit(PAGE_ROWS); }}>
          <option value="">All categories</option>
          {categoryList.map((c) => <option key={c.name} value={c.name}>{c.name} ({c.count})</option>)}
        </select>
        <input type="search" aria-label="Search issues" placeholder="Search message, rule, family, level, id…" value={text}
          onChange={(e) => { setText(e.target.value); setLimit(PAGE_ROWS); }} />
      </div>
      <div className="table-wrap">
        <table className="issue-table">
          <thead>
            <tr>
              {COLUMNS.map((c) => (
                <th key={c.key} aria-sort={sort.key === c.key ? (sort.descending ? 'descending' : 'ascending') : 'none'}>
                  <button type="button" onClick={() => sortBy(c.key)}>
                    {c.label}{sort.key === c.key ? (sort.descending ? ' ▼' : ' ▲') : ''}
                  </button>
                </th>
              ))}
            </tr>
          </thead>
          <tbody ref={body}>
            {rows.slice(0, limit).map((issue, index) => (
              <tr key={`${issue.ruleId}-${issue.uniqueId}-${issue.parameterKey ?? ''}-${index}`}
                className={issue.uniqueId === selected ? 'selected' : ''}
                onClick={() => onSelect(issue)}
                onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onSelect(issue); } }}
                tabIndex={0}
                aria-selected={issue.uniqueId === selected}>
                <td><SeverityBadge severity={issue.severity} /></td>
                <td>{issue.category}</td>
                <td>
                  {issue.message}
                  {issue.familyName && <span className="sub">{issue.familyName}{issue.typeName ? ` : ${issue.typeName}` : ''}</span>}
                </td>
                <td>{issue.levelName ?? '—'}</td>
                <td className="mono">{issue.ruleId}</td>
                <td className="mono">
                  {issue.elementId}
                  {unmapped.has(issue.uniqueId) && <span className="sub" title="This element isn't in the model's 3D view">not in 3D</span>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {rows.length > limit && (
        <button type="button" className="more" onClick={() => setLimit(limit + PAGE_ROWS)}>
          Show {Math.min(PAGE_ROWS, rows.length - limit)} more ({(rows.length - limit).toLocaleString('en-US')} left)
        </button>
      )}
      {rows.length === 0 && <p className="facts">No issue matches these filters.</p>}
    </section>
  );
}
