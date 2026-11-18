/**
 * The scan job's state machine (pure): which event moves a job from which state to which, plus the
 * retry and polling rules the server's job runner follows. Shared so the client can show the same states.
 *
 *   uploaded ──translationStarted──► translating ──translated──► viewable ──scanStarted──► scanning ──stored──► scanned
 *      │  └────────translated (model already translated)──────────►  │
 *      └──budgetReached──► blocked ◄──budgetReached────────────────┘      any active state ──failed──► failed
 *                          blocked ──resumed──► the state it was blocked in
 */

export type JobState = 'uploaded' | 'translating' | 'viewable' | 'scanning' | 'scanned' | 'blocked' | 'failed';

export type JobEvent =
  | { type: 'translationStarted' }
  | { type: 'translated' }
  | { type: 'scanStarted' }
  | { type: 'stored' }
  | { type: 'budgetReached' }
  | { type: 'resumed'; to: JobState }
  | { type: 'failed' };

/** States the runner works on; the others wait for the user (blocked) or are final. */
export const ACTIVE_STATES: readonly JobState[] = ['uploaded', 'translating', 'viewable', 'scanning'];

/** States right before a paid call: the only ones a budget check can block, and the only ones to resume to. */
const BEFORE_PAID_CALL: readonly JobState[] = ['uploaded', 'viewable'];

const MOVES: Record<Exclude<JobEvent['type'], 'failed' | 'budgetReached' | 'resumed'>, [from: JobState[], to: JobState]> = {
  translationStarted: [['uploaded'], 'translating'],
  translated: [['uploaded', 'translating'], 'viewable'],
  scanStarted: [['viewable'], 'scanning'],
  stored: [['scanning'], 'scanned'],
};

export class JobStateError extends Error {}

/** The state after `event`, or a JobStateError when the event isn't allowed in `state`. */
export function next(state: JobState, event: JobEvent): JobState {
  switch (event.type) {
    case 'failed':
      if (ACTIVE_STATES.includes(state) || state === 'blocked') {
        return 'failed';
      }
      break;
    case 'budgetReached':
      if (BEFORE_PAID_CALL.includes(state)) {
        return 'blocked';
      }
      break;
    case 'resumed':
      if (state === 'blocked' && BEFORE_PAID_CALL.includes(event.to)) {
        return event.to;
      }
      break;
    default: {
      const [from, to] = MOVES[event.type];
      if (from.includes(state)) {
        return to;
      }
    }
  }
  throw new JobStateError(`A job in state "${state}" can't take "${event.type}".`);
}

export const isActive = (state: JobState) => ACTIVE_STATES.includes(state);

/** Transient errors (network, HTTP 429 and 5xx) are retried this many times per stage, then the job fails. */
export const MAX_ATTEMPTS = 4;

/** Wait before retry number `attempt` (1-based): 2 s, 4 s, 8 s … capped at 60 s. */
export function retryDelayMs(attempt: number): number {
  return Math.min(2000 * 2 ** (attempt - 1), 60_000);
}

/** Wait between two status polls, by how long the stage has run: every 5 s for a minute, then 15 s, then 30 s. */
export function pollDelayMs(elapsedMs: number): number {
  return elapsedMs < 60_000 ? 5000 : elapsedMs < 600_000 ? 15_000 : 30_000;
}

/** A stage that polls longer than this fails with a timeout (APS's own limits are shorter for a work item). */
export const STAGE_TIMEOUT_MS = { translating: 45 * 60_000, scanning: 75 * 60_000 } as const;
