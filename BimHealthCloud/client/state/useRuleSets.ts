/** The rule sets to pick from (built-in Default first), re-read after an upload. */
import { useCallback, useEffect, useState } from 'react';
import type { RuleSetInfo } from '../../shared/api.ts';
import { getRuleSets } from '../services/api.ts';
import type { Loaded } from './useModel.ts';

export function useRuleSets(): { ruleSets: Loaded<RuleSetInfo[]>; reload: () => void } {
  const [ruleSets, setRuleSets] = useState<Loaded<RuleSetInfo[]>>({ kind: 'loading' });
  const [version, setVersion] = useState(0);
  const reload = useCallback(() => setVersion((v) => v + 1), []);
  useEffect(() => {
    let live = true;
    getRuleSets()
      .then((value) => live && setRuleSets({ kind: 'ready', value }))
      .catch((error: unknown) => live && setRuleSets({ kind: 'error', message: (error as Error).message }));
    return () => {
      live = false;
    };
  }, [version]);
  return { ruleSets, reload };
}
