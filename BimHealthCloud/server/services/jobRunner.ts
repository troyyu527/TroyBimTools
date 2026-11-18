/**
 * Runs scan jobs stage by stage (shared/jobState.ts): translate → scan → store. Each paid call passes the
 * usage meter first; progress is polled with back-off; every state is saved in the store, so `resumeAll`
 * picks jobs up again after a server restart.
 */
import { readFile } from 'node:fs/promises';
import type { Stage } from '../../shared/api.ts';
import {
  isActive, MAX_ATTEMPTS, next, pollDelayMs, retryDelayMs, STAGE_TIMEOUT_MS, type JobEvent, type JobState,
} from '../../shared/jobState.ts';
import { validateScanResult } from '../../shared/scanResult.ts';
import { DaError, type DesignAutomation, type WorkItemStatus } from './designAutomation.ts';
import { ARGS } from './healthActivity.ts';
import type { ModelDerivative } from './modelDerivative.ts';
import { statusOf, type Oss } from './oss.ts';
import type { JobChange, JobRecord, Store } from './store.ts';
import type { UsageMeter } from './usageMeter.ts';

/** The APS calls the pipeline makes: the real services in main.ts, fakes in the tests. */
export interface PipelineAps {
  oss: Pick<Oss, 'upload' | 'signedUrl' | 'download'>;
  modelDerivative: ModelDerivative;
  designAutomation: Pick<DesignAutomation, 'startWorkItem' | 'workItem'>;
}

export interface RunnerDeps {
  store: Store;
  aps: PipelineAps;
  meter: UsageMeter;
  /** Fully qualified activity id, e.g. "nick.HealthCheck+prod". */
  activityId: string;
  /** Rule set name → rules.json path. */
  ruleFiles: Record<string, string>;
  now?: () => number;
  sleep?: (ms: number) => Promise<void>;
  log?: (level: 'info' | 'warn' | 'error', message: string) => void;
}

export interface JobRunner {
  /** Works on the job in the background until it is scanned, failed or blocked. */
  start(jobId: number): void;
  /** Starts every job left active (after a restart). */
  resumeAll(): void;
  /** Moves a blocked job back to the state it was blocked in and starts it. */
  resume(jobId: number): JobRecord;
  /** Resolves when no job is being worked on. */
  idle(): Promise<void>;
  /** Stops working after the current call; saved state stays for resumeAll. */
  stop(): Promise<void>;
}

/** What one step decided: wait this long and step again, or stop working on the job. */
type StepResult = { wait: number } | 'done';

/** Signed URLs for a work item live this long: queue and run time of a long work item, with room to spare. */
const WORK_ITEM_URL_MINUTES = 120;

export function createJobRunner(deps: RunnerDeps): JobRunner {
  const { store, aps, meter, activityId, ruleFiles } = deps;
  const now = deps.now ?? Date.now;
  const wakers = new Set<() => void>();
  // the default sleep ends early on stop(), so shutting down doesn't wait out a 30 s poll delay
  const sleep = deps.sleep ?? ((ms: number) => new Promise<void>((resolve) => {
    const wake = () => { clearTimeout(timer); wakers.delete(wake); resolve(); };
    const timer = setTimeout(wake, ms);
    wakers.add(wake);
  }));
  const log = deps.log ?? (() => {});
  const running = new Map<number, Promise<void>>();
  let stopping = false;

  const iso = () => new Date(now()).toISOString();
  const update = (job: JobRecord, change: JobChange) => store.updateJob(job.id, change, iso());
  const elapsed = (job: JobRecord) => now() - Date.parse(job.stageStartedAt ?? job.updatedAt);

  /** Applies a state machine event; a new state starts its own clock and its own attempts. */
  function move(job: JobRecord, event: JobEvent, change: JobChange = {}): JobRecord {
    const state = next(job.state, event);
    return update(job, { state, stageStartedAt: iso(), attempts: 0, ...change });
  }

  const withStage = (job: JobRecord, stage: Stage, ms: number) => ({ ...job.stageMs, [stage]: Math.max(0, Math.round(ms)) });

  function fail(job: JobRecord, message: string): StepResult {
    log('warn', `Job ${job.id} failed in "${job.state}": ${message}`);
    move(job, { type: 'failed' }, { error: message });
    return 'done';
  }

  function block(job: JobRecord, message: string): StepResult {
    log('warn', `Job ${job.id} blocked: ${message}`);
    move(job, { type: 'budgetReached' }, { blockedFrom: job.state, error: message });
    return 'done';
  }

  async function step(job: JobRecord): Promise<StepResult> {
    const version = store.version(job.versionId);
    if (!version) {
      return fail(job, `Version ${job.versionId} is missing from the database.`);
    }

    switch (job.state) {
      case 'uploaded': {
        // Already translated (the same file before, or a restart after the request): no paid call.
        const translation = version.translated ? { status: 'success' } : await aps.modelDerivative.translation(version.urn);
        if (translation?.status === 'success') {
          store.markTranslated(version.id);
          move(job, { type: 'translated' }, { stageMs: withStage(job, 'translate', 0) });
          return { wait: 0 };
        }
        if (translation?.status === 'pending' || translation?.status === 'inprogress') {
          move(job, { type: 'translationStarted' });
          return { wait: pollDelayMs(0) };
        }
        const budget = meter.check('modelDerivative');
        if (!budget.ok) {
          return block(job, budget.message);
        }
        await aps.modelDerivative.translate(version.urn);
        meter.record('modelDerivative', job.id, version.urn);
        move(job, { type: 'translationStarted' });
        return { wait: pollDelayMs(0) };
      }

      case 'translating': {
        const translation = await aps.modelDerivative.translation(version.urn);
        if (translation?.status === 'success') {
          store.markTranslated(version.id);
          move(job, { type: 'translated' }, { stageMs: withStage(job, 'translate', elapsed(job)) });
          return { wait: 0 };
        }
        if (translation?.status === 'failed' || translation?.status === 'timeout') {
          return fail(job, `Model Derivative couldn't translate the model (manifest status "${translation.status}").`);
        }
        if (elapsed(job) > STAGE_TIMEOUT_MS.translating) {
          return fail(job, `The translation took longer than ${STAGE_TIMEOUT_MS.translating / 60_000} minutes.`);
        }
        return { wait: pollDelayMs(elapsed(job)) };
      }

      case 'viewable': {
        const rulesFile = ruleFiles[job.ruleSet];
        if (!rulesFile) {
          return fail(job, `Unknown rule set "${job.ruleSet}".`);
        }
        const budget = meter.check('automation');
        if (!budget.ok) {
          return block(job, budget.message);
        }
        const rulesKey = `jobs/${job.id}/rules.json`;
        await aps.oss.upload(rulesKey, await readFile(rulesFile));
        const workItemId = await aps.designAutomation.startWorkItem(activityId, {
          [ARGS.model]: { url: await aps.oss.signedUrl(version.objectKey, 'read', WORK_ITEM_URL_MINUTES), verb: 'get' },
          [ARGS.rules]: { url: await aps.oss.signedUrl(rulesKey, 'read', WORK_ITEM_URL_MINUTES), verb: 'get' },
          [ARGS.result]: { url: await aps.oss.signedUrl(resultKey(job), 'readwrite', WORK_ITEM_URL_MINUTES), verb: 'put' },
        });
        const usageId = meter.record('automation', job.id, workItemId);
        log('info', `Job ${job.id}: work item ${workItemId} started.`);
        move(job, { type: 'scanStarted' }, { workItemId, usageId });
        return { wait: pollDelayMs(0) };
      }

      case 'scanning': {
        if (!job.workItemId) {
          return fail(job, 'The job has no work item id.');
        }
        const item = await aps.designAutomation.workItem(job.workItemId);
        if (item.status === 'pending' || item.status === 'inprogress') {
          if (elapsed(job) > STAGE_TIMEOUT_MS.scanning) {
            return fail(job, `The work item took longer than ${STAGE_TIMEOUT_MS.scanning / 60_000} minutes.`);
          }
          return { wait: pollDelayMs(elapsed(job)) };
        }
        if (job.usageId !== null) {
          meter.settle(job.usageId, processingMinutes(item) ?? elapsed(job) / 60_000);
        }
        if (item.status !== 'success') {
          return fail(job, `The Design Automation work item ${item.id} ended with "${item.status}" (its report is in the developer hub's work item log).`);
        }
        const scanMs = elapsed(job);
        const storeStarted = now();
        let json: unknown;
        try {
          json = JSON.parse((await aps.oss.download(resultKey(job))).toString('utf8'));
        } catch (error) {
          if (error instanceof SyntaxError) {
            return fail(job, 'scan-result.json is not valid JSON.');
          }
          throw error;
        }
        const checked = validateScanResult(json);
        if (!checked.ok) {
          return fail(job, `scan-result.json doesn't match the schema: ${checked.errors.slice(0, 3).join('; ')}`);
        }
        // the result's modelTitle is Design Automation's local file name, "input": the model's name is the uploaded one
        const result = checked.result;
        store.saveScan({ modelId: version.modelId, versionId: version.id, jobId: job.id, source: 'cloud', result }, iso());
        const stageMs = { ...withStage(job, 'scan', scanMs), store: Math.round(now() - storeStarted) };
        move(job, { type: 'stored' }, { stageMs });
        log('info', `Job ${job.id} scanned: score ${result.score}, ${result.issues.length} issues; stages ${JSON.stringify(stageMs)} ms.`);
        return 'done';
      }

      default:
        return 'done';
    }
  }

  async function work(jobId: number): Promise<void> {
    while (!stopping) {
      const job = store.job(jobId);
      if (!job || !isActive(job.state)) {
        return;
      }
      let result: StepResult;
      try {
        result = await step(job);
      } catch (error) {
        const message = errorMessage(error);
        if (isTransient(error) && job.attempts + 1 < MAX_ATTEMPTS) {
          const attempts = job.attempts + 1;
          log('warn', `Job ${job.id} in "${job.state}": ${message}; retry ${attempts} of ${MAX_ATTEMPTS - 1}.`);
          update(job, { attempts });
          result = { wait: retryDelayMs(attempts) };
        } else {
          result = fail(job, message);
        }
      }
      if (result === 'done') {
        return;
      }
      if (result.wait > 0) {
        await sleep(result.wait);
      }
    }
  }

  const runner: JobRunner = {
    start(jobId) {
      if (stopping || running.has(jobId)) {
        return;
      }
      const done = work(jobId)
        .catch((error) => log('error', `Job ${jobId}: ${errorMessage(error)}`))
        .finally(() => running.delete(jobId));
      running.set(jobId, done);
    },

    resumeAll() {
      for (const job of store.jobsInStates(['uploaded', 'translating', 'viewable', 'scanning'])) {
        runner.start(job.id);
      }
    },

    resume(jobId) {
      const job = store.job(jobId);
      if (!job) {
        throw new Error(`No job ${jobId}.`);
      }
      const resumed = move(job, { type: 'resumed', to: job.blockedFrom as JobState }, { blockedFrom: null, error: null });
      runner.start(jobId);
      return resumed;
    },

    async idle() {
      while (running.size > 0) {
        await Promise.all(running.values());
      }
    },

    async stop() {
      stopping = true;
      for (const wake of [...wakers]) {
        wake();
      }
      await Promise.all(running.values());
    },
  };
  return runner;
}

const resultKey = (job: JobRecord) => `jobs/${job.id}/scan-result.json`;

/** Processing time of a finished work item, from its stats (download start → finish), in minutes. */
export function processingMinutes(item: WorkItemStatus): number | null {
  const from = Date.parse(String(item.stats?.timeDownloadStarted ?? item.stats?.timeQueued ?? ''));
  const to = Date.parse(String(item.stats?.timeFinished ?? item.stats?.timeUploadEnded ?? ''));
  return Number.isFinite(from) && Number.isFinite(to) && to >= from ? (to - from) / 60_000 : null;
}

/** Network failures, HTTP 429 and 5xx are worth another try; everything else fails the job. */
export function isTransient(error: unknown): boolean {
  const status = error instanceof DaError ? error.status : statusOf(error);
  if (status !== undefined) {
    return status === 429 || status >= 500;
  }
  const e = error as { message?: string; code?: string; cause?: { code?: string }; axiosError?: { code?: string } };
  const code = e?.code ?? e?.cause?.code ?? e?.axiosError?.code ?? '';
  return e?.message === 'fetch failed' || /^(ECONNRESET|ECONNREFUSED|ETIMEDOUT|ENOTFOUND|EAI_AGAIN|ECONNABORTED|UND_ERR_\w+)$/.test(code);
}

/** The message only: SDK errors carry the request (and its token) in other fields, which must never be logged. */
export function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
