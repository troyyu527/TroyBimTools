/** Upload a .rvt with a rule set (F1), the list of checked models with their latest score, and the rule sets. */
import { useEffect, useState, type FormEvent } from 'react';
import { MAX_UPLOAD_MB, type ModelSummary } from '../../shared/api.ts';
import { getModels, uploadModel } from '../services/api.ts';
import { SEVERITIES } from '../services/dashboard.ts';
import { RuleSetPicker, RuleSetsCard } from '../components/RuleSets.tsx';
import { SeverityBadge } from '../components/SeverityBadge.tsx';
import type { Loaded } from '../state/useModel.ts';
import { useRuleSets } from '../state/useRuleSets.ts';

type UploadState = { kind: 'idle' } | { kind: 'sending' } | { kind: 'error'; message: string };

/** Why this file can't be uploaded, or null when it can. */
export function fileProblem(file: File): string | null {
  if (!/\.rvt$/i.test(file.name)) {
    const ext = /\.[^.]+$/.exec(file.name)?.[0];
    return `Choose a Revit model (.rvt); "${file.name}" is ${ext ? `a ${ext} file` : 'not one'}. Families (.rfa) and templates (.rte) aren't checked.`;
  }
  if (file.size > MAX_UPLOAD_MB * 1024 * 1024) {
    return `This file is ${Math.ceil(file.size / (1024 * 1024))} MB; the limit is ${MAX_UPLOAD_MB} MB.`;
  }
  return null;
}

export function HomePage({ apsReady, navigate }: { apsReady: boolean; navigate: (hash: string) => void }) {
  const [models, setModels] = useState<Loaded<ModelSummary[]>>({ kind: 'loading' });
  const [file, setFile] = useState<File | null>(null);
  const [upload, setUpload] = useState<UploadState>({ kind: 'idle' });
  const [ruleSet, setRuleSet] = useState('Default');
  const { ruleSets, reload: reloadRuleSets } = useRuleSets();

  useEffect(() => {
    let live = true;
    getModels()
      .then((value) => live && setModels({ kind: 'ready', value }))
      .catch((error: unknown) => live && setModels({ kind: 'error', message: (error as Error).message }));
    return () => {
      live = false;
    };
  }, []);

  const problem = file ? fileProblem(file) : null;
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!file || problem) return;
    setUpload({ kind: 'sending' });
    try {
      const answer = await uploadModel(file, ruleSet);
      navigate(`#/models/${answer.modelId}`);
    } catch (error) {
      setUpload({ kind: 'error', message: (error as Error).message });
    }
  };

  return (
    <>
      <section className="card">
        <h2>Check a model</h2>
        <form className="upload" onSubmit={submit}>
          <input type="file" accept=".rvt" aria-label="Revit model"
            onChange={(e) => { setFile(e.target.files?.[0] ?? null); setUpload({ kind: 'idle' }); }} />
          <RuleSetPicker ruleSets={ruleSets} value={ruleSet} onChange={setRuleSet} />
          <button type="submit" disabled={!apsReady || !file || problem !== null || upload.kind === 'sending'}>
            {upload.kind === 'sending' ? 'Uploading…' : 'Upload and check'}
          </button>
        </form>
        <p className="facts">Revit 2025 or older, up to {MAX_UPLOAD_MB} MB. Upload only Autodesk sample models or your own test models.</p>
        {problem && <p role="alert">✖ {problem}</p>}
        {upload.kind === 'error' && <p role="alert">✖ Upload failed: {upload.message}</p>}
      </section>

      <section className="card">
        <h2>Models</h2>
        {models.kind === 'loading' && <p role="status">Loading…</p>}
        {models.kind === 'error' && <p role="alert">Couldn't read the models: {models.message}</p>}
        {models.kind === 'ready' && models.value.length === 0 && <p className="facts">No model checked yet.</p>}
        {models.kind === 'ready' && models.value.length > 0 && (
          <table className="plain models">
            <thead><tr><th>Model</th><th>Score</th><th>Issues</th><th>Last check</th></tr></thead>
            <tbody>
              {models.value.map((m) => (
                <tr key={m.id}>
                  <td><a href={`#/models/${m.id}`}>{m.name}</a></td>
                  <td>{m.latestScan ? m.latestScan.score.toFixed(1) : '—'}</td>
                  <td className="counts-inline">
                    {m.latestScan
                      ? SEVERITIES.map((s) => <SeverityBadge key={s} severity={s} count={m.latestScan!.counts[s]} />)
                      : (m.latestJob?.state ?? '—')}
                  </td>
                  <td>{m.latestScan ? `${new Date(m.latestScan.startedUtc).toLocaleString('en-US')}${m.latestScan.source === 'desktop' ? ' (desktop)' : ''}` : '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <RuleSetsCard ruleSets={ruleSets} onAdded={reloadRuleSets} />
    </>
  );
}
