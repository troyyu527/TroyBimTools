/**
 * The model in the APS Viewer, colored by each element's worst severity (F5), with a legend that turns
 * each color on and off. A focus request from the issue table isolates and fits the element (F6); a click
 * in the model reports the picked element back.
 */
import { useEffect, useMemo, useRef, useState } from 'react';
import type { Issue, Severity } from '../../shared/scanResult.ts';
import { getViewerToken } from '../services/api.ts';
import { colorPlan, elementOf, SEVERITIES, type ColorPlan } from '../services/dashboard.ts';
import { showModel, type ModelView } from '../services/viewer.ts';
import { SeverityBadge } from './SeverityBadge.tsx';

export interface Focus {
  uniqueId: string;
  /** Increases on every request, so clicking the same issue again re-fits the view. */
  request: number;
}

export interface ViewerPanelProps {
  urn: string;
  issues: Issue[];
  focus: Focus | null;
  /** The element clicked in the model (null: nothing or an element without a UniqueId). */
  onPick: (uniqueId: string | null) => void;
  /** Reports which issue elements the model has no 3D geometry for. */
  onMapped?: (plan: ColorPlan) => void;
}

export function ViewerPanel({ urn, issues, focus, onPick, onMapped }: ViewerPanelProps) {
  const container = useRef<HTMLDivElement>(null);
  const [view, setView] = useState<ModelView | null>(null);
  const [status, setStatus] = useState('Loading the model…');
  const [visible, setVisible] = useState<ReadonlySet<Severity>>(new Set(SEVERITIES));
  const pick = useRef(onPick);
  pick.current = onPick;

  useEffect(() => {
    const stop = new AbortController();
    setView(null);
    setStatus('Loading the model…');
    showModel(container.current!, urn, getViewerToken, stop.signal)
      .then((shown) => {
        setView(shown);
        setStatus('');
      })
      .catch((error: unknown) => {
        if (!stop.signal.aborted) {
          setStatus((error as Error).message);
        }
      });
    return () => stop.abort();
  }, [urn]);

  const plan = useMemo(() => (view ? colorPlan(issues, view.externalIds) : null), [view, issues]);

  useEffect(() => {
    if (view && plan) {
      view.color(plan, visible);
    }
  }, [view, plan, visible]);

  useEffect(() => {
    if (plan) {
      onMapped?.(plan);
    }
  }, [plan, onMapped]);

  useEffect(() => {
    if (!view) {
      return;
    }
    const uniqueIdOf = new Map(Object.entries(view.externalIds).map(([uniqueId, dbId]) => [dbId, uniqueId]));
    return view.onPick((dbId) => pick.current(dbId === null ? null : elementOf(dbId, uniqueIdOf, view.parentOf)));
  }, [view]);

  const missing = focus && view && view.externalIds[focus.uniqueId] === undefined;
  useEffect(() => {
    if (view && focus) {
      const dbId = view.externalIds[focus.uniqueId];
      if (dbId !== undefined) {
        view.focus(dbId);
      }
    }
  }, [view, focus]);

  const toggle = (s: Severity) => {
    const next = new Set(visible);
    if (next.has(s)) next.delete(s); else next.add(s);
    setVisible(next);
  };

  return (
    <section className="card viewer-panel" aria-label="3D model">
      <div ref={container} className="viewer" />
      {status && <p role="status" className="viewer-status">{status}</p>}
      {plan && (
        <div className="legend" role="group" aria-label="Colors">
          {SEVERITIES.map((s) => (
            <label key={s} className="toggle">
              <input type="checkbox" checked={visible.has(s)} onChange={() => toggle(s)} />
              <SeverityBadge severity={s} count={plan.dbIds[s].length} />
            </label>
          ))}
          <span className="facts">elements, colored by their worst issue</span>
          <button type="button" onClick={() => view?.showAll()}>Show all</button>
        </div>
      )}
      {missing && <p role="status" className="facts">This element isn't in the model's 3D view, so it can't be shown.</p>}
    </section>
  );
}
