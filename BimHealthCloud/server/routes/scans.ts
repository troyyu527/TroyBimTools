/** Jobs and scans: a job's progress, resuming a job the budget blocked, one scan with its issues, desktop import. */
import type { FastifyInstance } from 'fastify';
import { MAX_IMPORT_MB, type ImportAnswer, type Job, type ScanDetail } from '../../shared/api.ts';
import { JobStateError } from '../../shared/jobState.ts';
import { validateScanResult } from '../../shared/scanResult.ts';
import { jobView, type Pipeline } from './pipeline.ts';

export async function scanRoutes(app: FastifyInstance, { store, runner, now }: Pipeline): Promise<void> {
  const iso = () => new Date((now ?? Date.now)()).toISOString();

  app.get<{ Params: { id: string } }>('/api/jobs/:id', async (request, reply): Promise<Job | void> => {
    const job = store.job(Number(request.params.id));
    return job ? jobView(job) : reply.code(404).send({ error: 'No such job' });
  });

  /** After the budget was raised in .env (and the server restarted), or in a new month. */
  app.post<{ Params: { id: string } }>('/api/jobs/:id/resume', async (request, reply) => {
    if (!runner) {
      return reply.code(503).send({ error: 'APS not configured' });
    }
    const job = store.job(Number(request.params.id));
    if (!job) {
      return reply.code(404).send({ error: 'No such job' });
    }
    try {
      return jobView(runner.resume(job.id));
    } catch (error) {
      if (error instanceof JobStateError) {
        return reply.code(409).send({ error: error.message });
      }
      throw error;
    }
  });

  app.get<{ Params: { id: string } }>('/api/scans/:id', async (request, reply): Promise<ScanDetail | void> => {
    const scan = store.scan(Number(request.params.id));
    return scan ?? reply.code(404).send({ error: 'No such scan' });
  });

  /**
   * F10: a ScanResult the desktop add-in exported (Export → .json), stored as a "desktop" scan of this model.
   * A scan of another model (by its title) needs ?anyway=1; the same scan twice is refused.
   */
  app.post<{ Params: { id: string }; Querystring: { anyway?: string }; Body: unknown }>('/api/models/:id/scans/import',
    { bodyLimit: MAX_IMPORT_MB * 1024 * 1024 }, async (request, reply) => {
      const model = store.model(Number(request.params.id));
      if (!model) {
        return reply.code(404).send({ error: 'No such model' });
      }
      const checked = validateScanResult(request.body);
      if (!checked.ok) {
        return reply.code(400).send({
          error: `This isn't a scan result from the Model Health Checker (schema 2): ${checked.errors.slice(0, 3).join('; ')}.`,
        });
      }
      const result = checked.result;
      const title = model.name.replace(/\.rvt$/i, '');
      if (!sameModel(result.modelTitle, title) && request.query.anyway !== '1') {
        return reply.code(409).send({ error: `This scan is of "${result.modelTitle}", not "${title}".`, code: 'otherModel' });
      }
      const seen = store.findScan(model.id, 'desktop', result.startedUtc);
      if (seen !== null) {
        return reply.code(409).send({ error: `This desktop scan is already imported (scan ${seen}).`, code: 'duplicate' });
      }
      const scanId = store.saveScan({ modelId: model.id, versionId: null, jobId: null, source: 'desktop', result }, iso());
      return reply.code(201).send({ scanId } satisfies ImportAnswer);
    });
}

/**
 * The desktop scan's model title against the uploaded file's name (without .rvt), ignoring case. A local
 * copy of a workshared model is titled "<central>_<user>", so that counts as the same model too.
 */
export function sameModel(scanTitle: string, modelTitle: string): boolean {
  const a = scanTitle.trim().toLowerCase().replace(/\.rvt$/, '');
  const b = modelTitle.trim().toLowerCase();
  return a === b || a.startsWith(`${b}_`);
}
