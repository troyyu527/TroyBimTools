/** One scan with all its issues (read once: a stored scan never changes). */
import { useEffect, useState } from 'react';
import type { ScanDetail } from '../../shared/api.ts';
import { getScan } from '../services/api.ts';
import type { Loaded } from './useModel.ts';

export function useScan(id: number | null): Loaded<ScanDetail> | null {
  const [scan, setScan] = useState<Loaded<ScanDetail> | null>(null);
  useEffect(() => {
    if (id === null) {
      setScan(null);
      return;
    }
    let live = true;
    setScan({ kind: 'loading' });
    getScan(id)
      .then((value) => live && setScan({ kind: 'ready', value }))
      .catch((error: unknown) => live && setScan({ kind: 'error', message: (error as Error).message }));
    return () => {
      live = false;
    };
  }, [id]);
  return scan;
}
