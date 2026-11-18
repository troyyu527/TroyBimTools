/** What the model, scan and usage routes share: the store, the usage meter, and the APS side when configured. */
import type { Job } from '../../shared/api.ts';
import type { JobRunner } from '../services/jobRunner.ts';
import type { Oss } from '../services/oss.ts';
import type { RuleSets } from '../services/ruleSets.ts';
import type { JobRecord, Store } from '../services/store.ts';
import type { UsageMeter } from '../services/usageMeter.ts';

export interface Pipeline {
  store: Store;
  meter: UsageMeter;
  /** null while APS isn't configured: uploads and scans answer 503. */
  runner: JobRunner | null;
  oss: Pick<Oss, 'upload'> | null;
  /** The built-in and uploaded rule sets. */
  ruleSets: RuleSets;
  now?: () => number;
}

/** A job as the browser sees it, without the runner's bookkeeping. */
export function jobView({ stageStartedAt: _s, attempts: _a, workItemId: _w, usageId: _u, ...job }: JobRecord): Job {
  return job;
}
