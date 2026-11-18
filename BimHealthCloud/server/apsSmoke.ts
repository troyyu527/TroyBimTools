/**
 * `npm run aps:smoke -- <model.rvt>`: one real run of the whole pipeline (upload → translate → scan → store)
 * through the app's own routes, then the stage times (N4) and this month's usage. Makes paid calls within
 * the budget (at most one translation and one work item); `npm test` never does.
 */
import { readFile } from 'node:fs/promises';
import { basename } from 'node:path';
import type { Job, UploadAnswer, UsageReport } from '../shared/api.ts';
import { createServer } from './server.ts';
import { errorMessage } from './services/jobRunner.ts';

const file = process.argv[2];
if (!file?.toLowerCase().endsWith('.rvt')) {
  console.error('Usage: npm run aps:smoke -- <path to a .rvt>  (an Autodesk sample or your own test model, N6)');
  process.exit(2);
}

const server = createServer({ logger: false });
const { app, oss, runner } = server;
try {
  if (!oss || !runner) {
    throw new Error('APS not configured: fill in .env first.');
  }
  console.log(`OSS bucket: ${await oss.ensureBucket()}`);
  const started = Date.now();
  const response = await app.inject({
    method: 'POST',
    url: `/api/models?name=${encodeURIComponent(basename(file))}`,
    headers: { 'content-type': 'application/octet-stream' },
    body: await readFile(file),
  });
  if (response.statusCode !== 202) {
    throw new Error(`Upload answered ${response.statusCode}: ${response.body}`);
  }
  const upload = response.json<UploadAnswer>();
  console.log(`Uploaded: model ${upload.modelId}, version ${upload.versionId}, job ${upload.jobId}${upload.reused ? ' (same file as before: reused)' : ''}`);

  let last = '';
  const timer = setInterval(async () => {
    const job = (await app.inject({ url: `/api/jobs/${upload.jobId}` })).json<Job>();
    if (job.state !== last) {
      last = job.state;
      console.log(`${Math.round((Date.now() - started) / 1000)} s: ${job.state}`);
    }
  }, 2000);
  await runner.idle();
  clearInterval(timer);

  const job = (await app.inject({ url: `/api/jobs/${upload.jobId}` })).json<Job>();
  console.log(`Job ${job.id}: ${job.state}${job.error ? ` — ${job.error}` : ''}`);
  console.log(`Stage times (s): ${Object.entries(job.stageMs).map(([stage, ms]) => `${stage} ${(ms / 1000).toFixed(1)}`).join(', ')}; total ${((Date.now() - started) / 1000).toFixed(1)}`);
  if (job.scanId !== null) {
    const scan = (await app.inject({ url: `/api/scans/${job.scanId}` })).json();
    console.log(`Scan ${job.scanId}: score ${scan.score}, ${scan.elementCount} elements, ${scan.issues.length} issues (${JSON.stringify(scan.counts)})`);
  }
  const usage = (await app.inject({ url: '/api/usage' })).json<UsageReport>();
  console.log(`Usage ${usage.month}: ${JSON.stringify(usage.apis)}; paid tokens ${usage.paidTokens} of budget ${usage.budgetTokens}`);
  process.exitCode = job.state === 'scanned' ? 0 : 1;
} catch (error) {
  console.error(errorMessage(error));
  process.exitCode = 1;
} finally {
  await server.close();
}
