/** Jobs and scans: a job's progress, resuming a job the budget blocked, and one scan with its issues. */
import type { FastifyInstance } from 'fastify';
import type { Job, ScanDetail } from '../../shared/api.ts';
import { JobStateError } from '../../shared/jobState.ts';
import { jobView, type Pipeline } from './pipeline.ts';

export async function scanRoutes(app: FastifyInstance, { store, runner }: Pipeline): Promise<void> {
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
}
