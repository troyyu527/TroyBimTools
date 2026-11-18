/**
 * One model's detail, re-read every few seconds while its latest job is still running. A failed re-read
 * (the server restarting, say) keeps what is shown and tries again; only a failed first read is an error.
 */
import { useCallback, useEffect, useState } from 'react';
import type { ModelDetail } from '../../shared/api.ts';
import { isActive } from '../../shared/jobState.ts';
import { getModel } from '../services/api.ts';

export const POLL_MS = 3000;
/** Wait after a failed re-read. */
export const RETRY_MS = 5000;

export type Loaded<T> = { kind: 'loading' } | { kind: 'ready'; value: T } | { kind: 'error'; message: string };

export interface ModelState {
  model: Loaded<ModelDetail>;
  /** Set while re-reads fail: the message of the last failure. */
  retrying: string | null;
  reload: () => void;
}

export function useModel(id: number): ModelState {
  const [model, setModel] = useState<Loaded<ModelDetail>>({ kind: 'loading' });
  const [retrying, setRetrying] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const reload = useCallback(() => setVersion((v) => v + 1), []);

  useEffect(() => {
    let live = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    let shown = false;
    const read = () =>
      getModel(id)
        .then((value) => {
          if (!live) return;
          shown = true;
          setModel({ kind: 'ready', value });
          setRetrying(null);
          const job = value.latestJob;
          if (job && isActive(job.state)) {
            timer = setTimeout(read, POLL_MS);
          }
        })
        .catch((error: unknown) => {
          if (!live) return;
          const message = (error as Error).message;
          if (shown) {
            setRetrying(message);
            timer = setTimeout(read, RETRY_MS);
          } else {
            setModel({ kind: 'error', message });
          }
        });
    read();
    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, [id, version]);

  return { model, retrying, reload };
}
