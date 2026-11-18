/** One model's dashboard: job status, score, trend, the model colored by severity, and the issue table. */
import { useCallback, useMemo, useState } from 'react';
import type { Issue } from '../../shared/scanResult.ts';
import { isActive } from '../../shared/jobState.ts';
import { resumeJob, startScan } from '../services/api.ts';
import { trend, type ColorPlan } from '../services/dashboard.ts';
import { IssueTable } from '../components/IssueTable.tsx';
import { JobStatus } from '../components/JobStatus.tsx';
import { ScoreCard } from '../components/ScoreCard.tsx';
import { TrendChart } from '../components/TrendChart.tsx';
import { ViewerPanel, type Focus } from '../components/ViewerPanel.tsx';
import { useModel } from '../state/useModel.ts';
import { useScan } from '../state/useScan.ts';

export function ModelPage({ id, apsReady }: { id: number; apsReady: boolean }) {
  const { model, retrying, reload } = useModel(id);
  const [selected, setSelected] = useState<string | null>(null);
  const [focus, setFocus] = useState<Focus | null>(null);
  const [unmapped, setUnmapped] = useState<ReadonlySet<string>>(new Set());
  const [actionError, setActionError] = useState<string | null>(null);

  const detail = model.kind === 'ready' ? model.value : null;
  const latest = detail?.latestScan ?? null;
  const scan = useScan(latest?.id ?? null);
  const { points, change } = useMemo(() => trend(detail?.scans ?? []), [detail]);
  const version = detail?.versions.find((v) => v.id === latest?.versionId) ?? detail?.versions.at(-1) ?? null;
  const issues = scan?.kind === 'ready' ? scan.value.issues : null;

  const showIssue = useCallback((issue: Issue) => {
    setSelected(issue.uniqueId);
    setFocus((now) => ({ uniqueId: issue.uniqueId, request: (now?.request ?? 0) + 1 }));
  }, []);
  const onMapped = useCallback((plan: ColorPlan) => setUnmapped(new Set(plan.unmapped)), []);

  const act = (action: () => Promise<unknown>) => {
    setActionError(null);
    action().then(reload, (error: unknown) => setActionError((error as Error).message));
  };

  if (model.kind === 'loading') return <p role="status">Loading…</p>;
  if (model.kind === 'error') return <p role="alert">Couldn't read the model: {model.message}</p>;
  const m = model.value;
  const job = m.latestJob;
  const running = job !== null && isActive(job.state);

  return (
    <>
      <header className="page-head">
        <a href="#/">← Models</a>
        <h2>{m.name}</h2>
        <button type="button" disabled={!apsReady || running} onClick={() => act(() => startScan(m.id))}>
          {running ? 'Checking…' : 'Check again'}
        </button>
      </header>
      {actionError && <p role="alert">{actionError}</p>}
      {retrying && <p role="status" className="facts">Lost touch with the server ({retrying}); trying again…</p>}
      {job && job.state !== 'scanned' && <JobStatus job={job} onResume={() => act(() => resumeJob(job.id))} />}
      {latest && <ScoreCard scan={latest} change={change} />}
      {points.length > 1 && <TrendChart points={points} />}
      <div className="dashboard">
        {version?.translated && (
          <ViewerPanel urn={version.urn} issues={issues ?? []} focus={focus} onPick={setSelected} onMapped={onMapped} />
        )}
        {scan?.kind === 'loading' && <p role="status">Loading the issues…</p>}
        {scan?.kind === 'error' && <p role="alert">Couldn't read the scan: {scan.message}</p>}
        {issues && <IssueTable issues={issues} selected={selected} onSelect={showIssue} unmapped={unmapped} />}
      </div>
    </>
  );
}
