/** Server settings: the only reader of .env. APS values are optional: without them the server starts and reports "not configured". */
import { existsSync } from 'node:fs';

export interface ApsConfig {
  clientId: string;
  clientSecret: string;
  bucket: string;
  nickname: string;
}

export interface Config {
  port: number;
  /** null when any APS value is missing: the server still starts and reports "not configured". */
  aps: ApsConfig | null;
  /** Monthly budget for paid APS calls, in Flex tokens; 0 = free tier only. */
  budgetTokens: number;
  /** Another database file (HEALTH_DB), e.g. a demo copy; null = db/health.db. */
  dbFile: string | null;
}

/** Loads `.env` into process.env when the file exists (Node's own reader; existing variables win). */
export function readEnvFile(path = '.env'): void {
  if (existsSync(path)) {
    process.loadEnvFile(path);
  }
}

export function loadConfig(env: NodeJS.ProcessEnv = process.env): Config {
  const value = (name: string): string => env[name]?.trim() ?? '';
  const clientId = value('APS_CLIENT_ID');
  const clientSecret = value('APS_CLIENT_SECRET');
  const bucket = value('APS_BUCKET');
  const nickname = value('DA_NICKNAME');
  return {
    port: positiveNumber(value('PORT'), 3000, 'PORT'),
    aps: clientId && clientSecret && bucket && nickname ? { clientId, clientSecret, bucket, nickname } : null,
    budgetTokens: positiveNumber(value('BUDGET_TOKENS'), 0, 'BUDGET_TOKENS'),
    dbFile: value('HEALTH_DB') || null,
  };
}

function positiveNumber(text: string, fallback: number, name: string): number {
  if (text === '') {
    return fallback;
  }
  const n = Number(text);
  if (!Number.isFinite(n) || n < 0) {
    throw new Error(`${name} in .env must be a number of 0 or more, not "${text}".`);
  }
  return n;
}
