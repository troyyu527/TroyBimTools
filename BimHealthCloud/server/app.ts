/** Builds the Fastify app from its services (no listening), so tests can call it with inject(). */
import Fastify, { type FastifyInstance } from 'fastify';
import type { Config } from './config.ts';
import { healthRoutes } from './routes/health.ts';
import { modelRoutes } from './routes/models.ts';
import type { Pipeline } from './routes/pipeline.ts';
import { ruleSetRoutes } from './routes/ruleSets.ts';
import { scanRoutes } from './routes/scans.ts';
import { usageRoutes } from './routes/usage.ts';
import { viewerTokenRoutes } from './routes/viewerToken.ts';
import type { ApsAuth } from './services/apsAuth.ts';

export interface AppDeps {
  config: Config;
  /** null when APS isn't configured: routes that need it answer 503. */
  auth?: ApsAuth | null;
  /** Store, usage meter and job runner; without it only health and the viewer token are served. */
  pipeline?: Pipeline | null;
  logger?: boolean;
}

export function createApp({ config, auth = null, pipeline = null, logger = false }: AppDeps): FastifyInstance {
  const app = Fastify({ logger });
  app.setErrorHandler((error: Error & { statusCode?: number }, request, reply) => {
    const status = error.statusCode ?? 500;
    if (status === 413) {
      const limit = request.routeOptions.bodyLimit ?? app.initialConfig.bodyLimit ?? 0;
      return reply.code(413).send({ error: `The file is too large: this accepts up to ${sizeText(limit)}.` });
    }
    if (status === 415) {
      return reply.code(415).send({ error: `This doesn't accept "${request.headers['content-type'] ?? 'no content type'}".` });
    }
    if (status < 500) {
      return reply.code(status).send({ error: error.message });
    }
    request.log.error(error);
    return reply.code(500).send({ error: `The server failed: ${error.message}` });
  });
  app.register(healthRoutes, { config });
  app.register(viewerTokenRoutes, { auth });
  if (pipeline) {
    app.register(modelRoutes, pipeline);
    app.register(scanRoutes, pipeline);
    app.register(ruleSetRoutes, pipeline);
    app.register(usageRoutes, pipeline);
  }
  return app;
}

/** 209715200 → "200 MB", 525312 → "513 KB". */
export function sizeText(bytes: number): string {
  return bytes >= 1024 * 1024 ? `${Math.round(bytes / (1024 * 1024))} MB` : `${Math.round(bytes / 1024)} KB`;
}
