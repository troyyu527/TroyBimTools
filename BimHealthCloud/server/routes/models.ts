/**
 * Models: upload a .rvt (POST /api/models?name=…, raw bytes), list models, one model with its versions and
 * scan trend, and start another scan of a model's latest version.
 */
import { createHash } from 'node:crypto';
import type { FastifyInstance } from 'fastify';
import { MAX_UPLOAD_MB, type ModelDetail, type ModelSummary, type UploadAnswer } from '../../shared/api.ts';
import { toUrn } from '../../shared/urn.ts';
import { DEFAULT_RULE_SET } from '../services/ruleSets.ts';
import type { Pipeline } from './pipeline.ts';

/** A .rvt is an OLE compound file: it starts with these 8 bytes. */
const COMPOUND_FILE = Buffer.from([0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1]);
export const isRevitFile = (bytes: Buffer) => bytes.subarray(0, 8).equals(COMPOUND_FILE);

export async function modelRoutes(app: FastifyInstance, pipeline: Pipeline): Promise<void> {
  const { store, runner, oss, ruleSets } = pipeline;
  const now = () => new Date((pipeline.now ?? Date.now)()).toISOString();

  app.addContentTypeParser('application/octet-stream', { parseAs: 'buffer', bodyLimit: MAX_UPLOAD_MB * 1024 * 1024 },
    (_request, body, done) => done(null, body));

  const ruleSetOf = (value: unknown) => (value === undefined || value === '' ? DEFAULT_RULE_SET : typeof value === 'string' ? ruleSets.resolve(value) : null);
  const unknownRuleSet = () => ({ error: `Unknown rule set; choose one of: ${ruleSets.list().map((r) => r.name).join(', ')}.` });

  app.post<{ Querystring: { name?: string; ruleSet?: string }; Body: Buffer }>('/api/models', async (request, reply) => {
    if (!runner || !oss) {
      return reply.code(503).send({ error: 'APS not configured' });
    }
    const name = (request.query.name ?? '').trim();
    if (!/^[^\/:*?"<>|]{1,200}\.rvt$/i.test(name)) {
      return reply.code(400).send({ error: 'Give the file name of a .rvt file in ?name=.' });
    }
    const ruleSet = ruleSetOf(request.query.ruleSet);
    if (!ruleSet) {
      return reply.code(400).send(unknownRuleSet());
    }
    const body = request.body;
    if (!Buffer.isBuffer(body) || body.length === 0) {
      return reply.code(400).send({ error: 'Send the file as the request body (Content-Type: application/octet-stream).' });
    }
    if (!isRevitFile(body)) {
      return reply.code(400).send({ error: `"${name}" isn't a Revit model: a .rvt file starts with the signature of a compound file, and this one doesn't.` });
    }

    const started = Date.now();
    const sha256 = createHash('sha256').update(body).digest('hex');
    let version = store.findVersion(name, sha256);
    let reused = version !== null;
    if (!version) {
      const objectKey = `models/${sha256.slice(0, 16)}/${name.replace(/[^A-Za-z0-9._-]+/g, '-')}`;
      const stored = await oss.upload(objectKey, body);
      ({ version, reused } = store.addVersion({ name, sha256, objectKey, urn: toUrn(stored.objectId), size: stored.size || body.length }, now()));
    }
    const job = store.createJob(version.id, ruleSet, now());
    store.updateJob(job.id, { stageMs: { upload: reused ? 0 : Date.now() - started } }, now());
    runner.start(job.id);
    const answer: UploadAnswer = { modelId: version.modelId, versionId: version.id, jobId: job.id, reused };
    return reply.code(202).send(answer);
  });

  app.get('/api/models', async (): Promise<ModelSummary[]> => store.models());

  app.get<{ Params: { id: string } }>('/api/models/:id', async (request, reply): Promise<ModelDetail | void> => {
    const model = store.model(Number(request.params.id));
    return model ?? reply.code(404).send({ error: 'No such model' });
  });

  app.post<{ Params: { id: string }; Body: { ruleSet?: string } | undefined }>('/api/models/:id/scans', async (request, reply) => {
    if (!runner) {
      return reply.code(503).send({ error: 'APS not configured' });
    }
    const version = store.latestVersion(Number(request.params.id));
    if (!version) {
      return reply.code(404).send({ error: 'No such model' });
    }
    const ruleSet = ruleSetOf(request.body?.ruleSet);
    if (!ruleSet) {
      return reply.code(400).send(unknownRuleSet());
    }
    const job = store.createJob(version.id, ruleSet, now());
    store.updateJob(job.id, { stageMs: { upload: 0 } }, now());
    runner.start(job.id);
    return reply.code(202).send({ jobId: job.id });
  });
}
