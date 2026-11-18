/**
 * Where the latest job is: its stages, a stopped job's message (with the report's last lines when Design
 * Automation failed), and Resume for a job the budget blocked.
 */
import type { Job, Stage } from '../../shared/api.ts';
import type { JobState } from '../../shared/jobState.ts';

const STEPS: { state: JobState; label: string }[] = [
  { state: 'uploaded', label: 'Uploaded' },
  { state: 'translating', label: 'Preparing the 3D view' },
  { state: 'viewable', label: 'Ready to check' },
  { state: 'scanning', label: 'Checking in Revit (cloud)' },
  { state: 'scanned', label: 'Done' },
];
const STAGES: Stage[] = ['upload', 'translate', 'scan', 'store'];

export function JobStatus({ job, onResume }: { job: Job; onResume: () => void }) {
  const at = STEPS.findIndex((s) => s.state === (job.state === 'blocked' || job.state === 'failed' ? job.blockedFrom ?? lastStep(job) : job.state));
  const times = STAGES.filter((s) => job.stageMs[s] !== undefined).map((s) => `${s} ${((job.stageMs[s] ?? 0) / 1000).toFixed(1)} s`);
  // the first line is the message; the runner puts details (manifest messages, report lines) on the next ones
  const [headline, ...details] = (job.error ?? '').split('\n');
  return (
    <section className={`card job job-${job.state}`} aria-label="Latest job">
      <ol className="steps">
        {STEPS.map((step, i) => (
          <li key={step.state} className={i < at || job.state === 'scanned' ? 'done' : i === at ? (job.state === 'failed' ? 'stopped' : 'current') : ''}>
            {step.label}{i === at && (job.state === 'translating' || job.state === 'scanning') ? '…' : ''}
          </li>
        ))}
      </ol>
      {job.state === 'failed' && (
        <div role="alert" className="job-message">
          <p>✖ The check stopped: {headline}</p>
          {details.length > 0 && <pre className="report">{details.join('\n')}</pre>}
        </div>
      )}
      {job.state === 'blocked' && (
        <div role="alert" className="job-message">
          <p>■ Waiting: {headline}</p>
          <p className="facts">
            Nothing was charged. Raise BUDGET_TOKENS in the server's .env and restart it (or wait for next month), then resume.{' '}
            <button type="button" onClick={onResume}>Resume</button>
          </p>
        </div>
      )}
      {times.length > 0 && <p className="facts">Stage times: {times.join(' · ')}</p>}
    </section>
  );
}

/** For a failed job: the step it stopped in, from the stages it finished. */
function lastStep(job: Job): JobState {
  if (job.stageMs.scan !== undefined) return 'scanned';
  if (job.stageMs.translate !== undefined) return 'scanning';
  return 'translating';
}
