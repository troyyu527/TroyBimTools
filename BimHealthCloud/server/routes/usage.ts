/** GET /api/usage: this month's paid APS calls, the free units left and the budget (F9). */
import type { FastifyInstance } from 'fastify';
import type { UsageReport } from '../../shared/api.ts';
import type { Pipeline } from './pipeline.ts';

export async function usageRoutes(app: FastifyInstance, { meter }: Pipeline): Promise<void> {
  app.get('/api/usage', async (): Promise<UsageReport> => meter.report());
}
