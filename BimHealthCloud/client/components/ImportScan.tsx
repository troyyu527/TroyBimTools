/**
 * F10: import a scan the desktop add-in exported (Export → "Scan result for BIM Health Cloud (*.json)").
 * A scan of another model is only imported after the user says so.
 */
import { useState } from 'react';
import { MAX_IMPORT_MB } from '../../shared/api.ts';
import { ApiError, importScan } from '../services/api.ts';

type State =
  | { kind: 'idle' }
  | { kind: 'sending' }
  | { kind: 'ask'; file: File; message: string }
  | { kind: 'done' }
  | { kind: 'error'; message: string };

export function ImportScan({ modelId, onImported }: { modelId: number; onImported: () => void }) {
  const [state, setState] = useState<State>({ kind: 'idle' });

  const send = async (file: File, anyway = false) => {
    if (!/\.json$/i.test(file.name)) {
      setState({ kind: 'error', message: `Choose the .json a desktop scan was exported to; "${file.name}" isn't one.` });
      return;
    }
    if (file.size > MAX_IMPORT_MB * 1024 * 1024) {
      setState({ kind: 'error', message: `A scan result can be up to ${MAX_IMPORT_MB} MB.` });
      return;
    }
    setState({ kind: 'sending' });
    try {
      await importScan(modelId, file, anyway);
      setState({ kind: 'done' });
      onImported();
    } catch (error) {
      const message = (error as Error).message;
      setState(error instanceof ApiError && error.code === 'otherModel' ? { kind: 'ask', file, message } : { kind: 'error', message });
    }
  };

  return (
    <div className="import">
      <label>
        Import a desktop scan{' '}
        <input type="file" accept=".json" aria-label="Desktop scan" disabled={state.kind === 'sending'}
          onChange={(e) => { const f = e.target.files?.[0]; e.target.value = ''; if (f) void send(f); }} />
      </label>
      {state.kind === 'sending' && <span role="status">Importing…</span>}
      {state.kind === 'done' && <span role="status">✓ Imported: it is in the trend as a desktop scan.</span>}
      {state.kind === 'error' && <span role="alert">✖ {state.message}</span>}
      {state.kind === 'ask' && (
        <span role="alert">
          ▲ {state.message}{' '}
          <button type="button" onClick={() => void send(state.file, true)}>Import anyway</button>{' '}
          <button type="button" className="link" onClick={() => setState({ kind: 'idle' })}>Cancel</button>
        </span>
      )}
    </div>
  );
}
