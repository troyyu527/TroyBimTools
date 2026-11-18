/** Wires the real server from .env: store, usage meter, APS services, job runner and the Fastify app. */
import { fileURLToPath } from 'node:url';
import type { FastifyInstance } from 'fastify';
import { RATES } from '../shared/rates.ts';
import { createApp } from './app.ts';
import { loadConfig, readEnvFile, type Config } from './config.ts';
import { createApsAuth, sdkTokenRequest } from './services/apsAuth.ts';
import { createDesignAutomation } from './services/designAutomation.ts';
import { DEFAULT_RULES, healthCheckId } from './services/healthActivity.ts';
import { createJobRunner, type JobRunner } from './services/jobRunner.ts';
import { createModelDerivative } from './services/modelDerivative.ts';
import { createOss, type Oss } from './services/oss.ts';
import { createStore, type Store } from './services/store.ts';
import { createUsageMeter } from './services/usageMeter.ts';

/** The local database (ignored by git). */
export const DB_FILE = fileURLToPath(new URL('../db/health.db', import.meta.url));

/** Rule set name → rules.json; Step 5 adds more. */
const RULE_SETS: Record<string, string> = { Default: DEFAULT_RULES };

export interface Server {
  config: Config;
  app: FastifyInstance;
  store: Store;
  oss: Oss | null;
  runner: JobRunner | null;
  /** Stops the runner (jobs keep their saved state) and closes the app and the database. */
  close(): Promise<void>;
}

export function createServer({ logger = true } = {}): Server {
  readEnvFile();
  const config = loadConfig();
  const store = createStore(DB_FILE);
  const meter = createUsageMeter(store, RATES, config.budgetTokens);
  const auth = config.aps ? createApsAuth(sdkTokenRequest(config.aps)) : null;

  let oss: Oss | null = null;
  let runner: JobRunner | null = null;
  if (config.aps && auth) {
    oss = createOss(auth, config.aps.bucket);
    runner = createJobRunner({
      store,
      meter,
      aps: { oss, modelDerivative: createModelDerivative(auth), designAutomation: createDesignAutomation(auth) },
      activityId: healthCheckId(config.aps.nickname),
      ruleFiles: RULE_SETS,
      log: (level, message) => app.log[level](message),
    });
  }

  const app = createApp({ config, auth, pipeline: { store, meter, runner, oss, ruleSets: Object.keys(RULE_SETS) }, logger });
  return {
    config, app, store, oss, runner,
    async close() {
      await runner?.stop();
      await app.close();
      store.close();
    },
  };
}
