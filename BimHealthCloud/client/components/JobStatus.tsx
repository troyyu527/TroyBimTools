/** Where the latest job is: its stages, a stopped job's message, and Resume for a job the budget blocked. */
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
  const at = STEPS.findIndex((s) => s.state === (job.state === 'blocked' ? job.blockedFrom : job.state));
  const times = STAGES.filter((s) => job.stageMs[s] !== undefined).map((s) => `${s} ${((job.stageMs[s] ?? 0) / 1000).toFixed(1)} s`);
  return (
    <section className={`card job job-${job.state}`} aria-label="Latest job">
      <ol className="steps">
        {STEPS.map((step, i) => (
          <li key={step.state} className={i < at || job.state === 'scanned' ? 'done' : i === at ? 'current' : ''}>
            {step.label}{i === at && (job.state === 'translating' || job.state === 'scanning') ? '…' : ''}
          </li>
        ))}
      </ol>
      {job.state === 'failed' && <p role="alert" className="job-message">✖ The check stopped: {job.error}</p>}
      {job.state === 'blocked' && (
        <p role="alert" className="job-message">
          ■ Waiting: {job.error}{' '}
          <button type="button" onClick={onResume}>Resume</button>
        </p>
      )}
      {times.length > 0 && <p className="facts">Stage times: {times.join(' · ')}</p>}
    </section>
  );
}
