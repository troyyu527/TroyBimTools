/** GET /api/viewer-token: a short-lived token that can only read translated models (viewables:read, N1). */
import type { FastifyInstance } from 'fastify';
import type { ViewerToken } from '../../shared/viewer.ts';
import type { ApsAuth } from '../services/apsAuth.ts';

export async function viewerTokenRoutes(app: FastifyInstance, { auth }: { auth: ApsAuth | null }): Promise<void> {
  app.get('/api/viewer-token', async (_request, reply): Promise<ViewerToken | void> => {
    if (!auth) {
      return reply.code(503).send({ error: 'APS not configured' });
    }
    const token = await auth.getToken(['viewables:read']);
    reply.header('Cache-Control', 'no-store');
    return { accessToken: token.accessToken, expiresInSeconds: Math.max(0, Math.floor((token.expiresAt - Date.now()) / 1000)) };
  });
}
