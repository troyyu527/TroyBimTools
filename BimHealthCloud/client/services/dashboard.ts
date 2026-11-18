/**
 * Pure helpers behind the dashboard: worst severity per element, which Viewer dbIds get which color,
 * filtering and sorting the issue table, and the score trend. No DOM, no Viewer: tested directly.
 */
import type { ScanSummary } from '../../shared/api.ts';
import type { Issue, Severity } from '../../shared/scanResult.ts';

/** Worst first. */
export const SEVERITIES: readonly Severity[] = ['critical', 'warning', 'info'];

/** Status colors (critical, warning) and a calm blue for info; always shown with an icon and a label. */
export const SEVERITY_STYLE: Record<Severity, { color: string; icon: string; label: string }> = {
  critical: { color: '#d03b3b', icon: '✖', label: 'Critical' },
  warning: { color: '#fab219', icon: '▲', label: 'Warning' },
  info: { color: '#3b7dd8', icon: '●', label: 'Info' },
};

const rank = (s: Severity) => SEVERITIES.indexOf(s);

/** Each element's worst severity, by Revit UniqueId. */
export function worstByElement(issues: readonly Issue[]): Map<string, Severity> {
  const worst = new Map<string, Severity>();
  for (const issue of issues) {
    const current = worst.get(issue.uniqueId);
    if (!current || rank(issue.severity) < rank(current)) {
      worst.set(issue.uniqueId, issue.severity);
    }
  }
  return worst;
}

export interface ColorPlan {
  /** Viewer dbIds to color, per severity (each element once, in its worst severity). */
  dbIds: Record<Severity, number[]>;
  /** Elements with issues the Viewer doesn't have (e.g. not in a 3D view): listed, not colored. */
  unmapped: string[];
}

/**
 * The Viewer's UniqueId → dbId mapping without the elements that have no geometry in the view (Revit Spaces
 * and Rooms, for example, are in the property data but not drawn): those can't be colored or shown.
 */
export function shownIds(externalIds: Readonly<Record<string, number>>, hasGeometry: (dbId: number) => boolean): Record<string, number> {
  return Object.fromEntries(Object.entries(externalIds).filter(([, dbId]) => hasGeometry(dbId)));
}

/** Turns issues into Viewer colors through the model's UniqueId → dbId mapping. */
export function colorPlan(issues: readonly Issue[], externalIds: Readonly<Record<string, number>>): ColorPlan {
  const plan: ColorPlan = { dbIds: { critical: [], warning: [], info: [] }, unmapped: [] };
  for (const [uniqueId, severity] of worstByElement(issues)) {
    const dbId = externalIds[uniqueId];
    if (dbId === undefined) {
      plan.unmapped.push(uniqueId);
    } else {
      plan.dbIds[severity].push(dbId);
    }
  }
  return plan;
}

/** "#d03b3b" → [0.82, 0.23, 0.23] for the Viewer's theming colors. */
export function hexToRgb(hex: string): [number, number, number] {
  const n = Number.parseInt(hex.slice(1), 16);
  return [((n >> 16) & 255) / 255, ((n >> 8) & 255) / 255, (n & 255) / 255];
}

export interface IssueFilter {
  severities: ReadonlySet<Severity>;
  /** '' = all categories. */
  category: string;
  /** Matches message, rule, family, type, level, parameter or element id; case-insensitive. */
  text: string;
}

export type SortKey = 'severity' | 'category' | 'ruleId' | 'message' | 'elementId' | 'levelName';
export interface IssueSort { key: SortKey; descending: boolean }

export function filterIssues(issues: readonly Issue[], filter: IssueFilter): Issue[] {
  const text = filter.text.trim().toLowerCase();
  return issues.filter((i) =>
    filter.severities.has(i.severity)
    && (filter.category === '' || i.category === filter.category)
    && (text === '' || [i.message, i.ruleId, i.familyName, i.typeName, i.levelName, i.parameterName, String(i.elementId)]
      .some((field) => field?.toLowerCase().includes(text))));
}

/** Stable sort; ties keep the engine's order. Severity sorts worst first when ascending. */
export function sortIssues(issues: readonly Issue[], { key, descending }: IssueSort): Issue[] {
  const value = (i: Issue): string | number =>
    key === 'severity' ? rank(i.severity) : key === 'elementId' ? i.elementId : (i[key] ?? '');
  const sign = descending ? -1 : 1;
  return issues
    .map((issue, index) => ({ issue, index }))
    .sort((a, b) => {
      const x = value(a.issue);
      const y = value(b.issue);
      const order = typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y));
      return order !== 0 ? sign * order : a.index - b.index;
    })
    .map(({ issue }) => issue);
}

/** Categories present, most issues first. */
export function categories(issues: readonly Issue[]): { name: string; count: number }[] {
  const counts = new Map<string, number>();
  for (const i of issues) {
    counts.set(i.category, (counts.get(i.category) ?? 0) + 1);
  }
  return [...counts].map(([name, count]) => ({ name, count })).sort((a, b) => b.count - a.count || a.name.localeCompare(b.name));
}

export interface TrendPoint {
  scanId: number;
  /** Epoch ms of the scan. */
  at: number;
  score: number;
  source: 'cloud' | 'desktop';
}

/** The scans in time order, and the change of the latest score against the one before. */
export function trend(scans: readonly ScanSummary[]): { points: TrendPoint[]; change: number | null } {
  const points = scans
    .map((s) => ({ scanId: s.id, at: Date.parse(s.startedUtc), score: s.score, source: s.source }))
    .sort((a, b) => a.at - b.at || a.scanId - b.scanId);
  const change = points.length >= 2 ? round1(points[points.length - 1].score - points[points.length - 2].score) : null;
  return { points, change };
}

const round1 = (n: number) => Math.round(n * 10) / 10;

/** The Revit element a picked dbId belongs to: the dbId itself or its nearest parent with a UniqueId. */
export function elementOf(dbId: number, uniqueIdOf: ReadonlyMap<number, string>, parentOf: (dbId: number) => number | null): string | null {
  for (let id: number | null = dbId, depth = 0; id !== null && depth < 50; id = parentOf(id), depth++) {
    const uniqueId = uniqueIdOf.get(id);
    if (uniqueId) {
      return uniqueId;
    }
  }
  return null;
}
