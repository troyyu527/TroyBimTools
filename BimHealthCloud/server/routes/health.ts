/** GET /api/health: the server is up, and whether APS is configured (never the values themselves). */
import type { FastifyInstance } from 'fastify';
import type { HealthAnswer } from '../../shared/health.ts';
import type { Config } from '../config.ts';

export async function healthRoutes(app: FastifyInstance, { config }: { config: Config }): Promise<void> {
  app.get('/api/health', async (): Promise<HealthAnswer> => ({
    ok: true,
    aps: config.aps ? 'configured' : 'not configured',
  }));
}
