/** Builds the Fastify app from its services (no listening), so tests can call it with inject(). */
import Fastify, { type FastifyInstance } from 'fastify';
import type { Config } from './config.ts';
import { healthRoutes } from './routes/health.ts';
import { viewerTokenRoutes } from './routes/viewerToken.ts';
import type { ApsAuth } from './services/apsAuth.ts';

export interface AppDeps {
  config: Config;
  /** null when APS isn't configured: routes that need it answer 503. */
  auth?: ApsAuth | null;
  logger?: boolean;
}

export function createApp({ config, auth = null, logger = false }: AppDeps): FastifyInstance {
  const app = Fastify({ logger });
  app.register(healthRoutes, { config });
  app.register(viewerTokenRoutes, { auth });
  return app;
}
