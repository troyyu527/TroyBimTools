/** Builds the Fastify app from its services (no listening), so tests can call it with inject(). */
import Fastify, { type FastifyInstance } from 'fastify';
import type { Config } from './config.ts';
import { healthRoutes } from './routes/health.ts';

export interface AppDeps {
  config: Config;
  logger?: boolean;
}

export function createApp({ config, logger = false }: AppDeps): FastifyInstance {
  const app = Fastify({ logger });
  app.register(healthRoutes, { config });
  return app;
}
