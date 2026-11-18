/**
 * Rule sets: the list to pick from (GET /api/rule-sets) and uploading a rule file
 * (POST /api/rule-sets?fileName=…, the file's text). A file with a rule the engine would skip is refused
 * with the engine's messages.
 */
import type { FastifyInstance } from 'fastify';
import type { RuleSetInfo, RuleSetRefusal } from '../../shared/api.ts';
import { MAX_RULE_FILE_KB } from '../../shared/ruleSet.ts';
import type { Pipeline } from './pipeline.ts';

export async function ruleSetRoutes(app: FastifyInstance, { ruleSets, now }: Pipeline): Promise<void> {
  const iso = () => new Date((now ?? Date.now)()).toISOString();

  app.get('/api/rule-sets', async (): Promise<RuleSetInfo[]> => ruleSets.list());

  // text/plain keeps comments and trailing commas (the engine reads both); application/json arrives parsed
  app.post<{ Querystring: { fileName?: string }; Body: unknown }>('/api/rule-sets', { bodyLimit: MAX_RULE_FILE_KB * 1024 + 1024 },
    async (request, reply) => {
      const body = request.body;
      const text = typeof body === 'string' ? body : body !== undefined && body !== null ? JSON.stringify(body) : '';
      if (text.trim() === '') {
        return reply.code(400).send({ error: 'Send the rule file as the request body.', problems: [] } satisfies RuleSetRefusal);
      }
      const added = ruleSets.add(request.query.fileName ?? 'rules.json', text, iso());
      if (!added.ok) {
        return reply.code(400).send({ error: added.error, problems: added.problems } satisfies RuleSetRefusal);
      }
      return reply.code(201).send(added.answer);
    });
}
