/** Upload a .rvt (F1) and the list of checked models with their latest score. */
import { useEffect, useState, type FormEvent } from 'react';
import { MAX_UPLOAD_MB, type ModelSummary } from '../../shared/api.ts';
import { getModels, uploadModel } from '../services/api.ts';
import { SEVERITIES } from '../services/dashboard.ts';
import { SeverityBadge } from '../components/SeverityBadge.tsx';
import type { Loaded } from '../state/useModel.ts';

type UploadState = { kind: 'idle' } | { kind: 'sending' } | { kind: 'error'; message: string };

export function HomePage({ apsReady, navigate }: { apsReady: boolean; navigate: (hash: string) => void }) {
  const [models, setModels] = useState<Loaded<ModelSummary[]>>({ kind: 'loading' });
  const [file, setFile] = useState<File | null>(null);
  const [upload, setUpload] = useState<UploadState>({ kind: 'idle' });

  useEffect(() => {
    let live = true;
    getModels()
      .then((value) => live && setModels({ kind: 'ready', value }))
      .catch((error: unknown) => live && setModels({ kind: 'error', message: (error as Error).message }));
    return () => {
      live = false;
    };
  }, []);

  const tooBig = file !== null && file.size > MAX_UPLOAD_MB * 1024 * 1024;
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!file || tooBig) return;
    setUpload({ kind: 'sending' });
    try {
      const answer = await uploadModel(file);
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
          <span className="facts">Revit 2025 or older, up to {MAX_UPLOAD_MB} MB · rule set: Default</span>
          <button type="submit" disabled={!apsReady || !file || tooBig || upload.kind === 'sending'}>
            {upload.kind === 'sending' ? 'Uploading…' : 'Upload and check'}
          </button>
        </form>
        {!apsReady && <p className="facts">Uploads need the APS values in the server's .env.</p>}
        {tooBig && <p role="alert">This file is larger than {MAX_UPLOAD_MB} MB.</p>}
        {upload.kind === 'error' && <p role="alert">Upload failed: {upload.message}</p>}
        <p className="facts">Upload only Autodesk sample models or your own test models.</p>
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
                  <td>{m.latestScan ? new Date(m.latestScan.startedUtc).toLocaleString('en-US') : '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </>
  );
}
