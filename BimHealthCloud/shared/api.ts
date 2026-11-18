/** What the server's JSON routes answer: models, versions, jobs, scans and usage. */
import type { JobState } from './jobState.ts';
import type { PaidApi } from './rates.ts';
import type { Issue, RuleProblem, Severity } from './scanResult.ts';

export type Stage = 'upload' | 'translate' | 'scan' | 'store';

export interface Job {
  id: number;
  modelId: number;
  versionId: number;
  ruleSet: string;
  state: JobState;
  /** The state a blocked job goes back to when resumed. */
  blockedFrom: JobState | null;
  error: string | null;
  /** Milliseconds each finished stage took (N4). */
  stageMs: Partial<Record<Stage, number>>;
  /** Id of the scan the job stored, once "scanned". */
  scanId: number | null;
  createdAt: string;
  updatedAt: string;
}

export interface Version {
  id: number;
  urn: string;
  size: number;
  translated: boolean;
  uploadedAt: string;
}

export interface ScanSummary {
  id: number;
  modelId: number;
  versionId: number | null;
  jobId: number | null;
  source: 'cloud' | 'desktop';
  ruleSetName: string;
  startedUtc: string;
  durationMs: number;
  elementCount: number;
  score: number;
  counts: Record<Severity, number>;
}

export interface ScanDetail extends ScanSummary {
  revitVersion: string;
  ruleSetVersion: string;
  ruleProblems: RuleProblem[];
  issues: Issue[];
}

export interface ModelSummary {
  id: number;
  name: string;
  createdAt: string;
  latestScan: ScanSummary | null;
  latestJob: Job | null;
}

export interface ModelDetail extends ModelSummary {
  versions: Version[];
  /** Oldest first: the trend (F7). */
  scans: ScanSummary[];
}

export interface UploadAnswer {
  modelId: number;
  versionId: number;
  jobId: number;
  /** true when the same file was uploaded before: no new upload or translation. */
  reused: boolean;
}

export interface UsageRow {
  id: number;
  at: string;
  api: PaidApi;
  jobId: number | null;
  units: number;
  estimated: boolean;
  reference: string | null;
}

export interface UsageReport {
  /** Calendar month (UTC), e.g. "2026-11". */
  month: string;
  /** Monthly budget for paid tokens; 0 = free tier only. */
  budgetTokens: number;
  /** Tokens spent beyond the free units this month. */
  paidTokens: number;
  ratesChecked: string;
  apis: Record<PaidApi, { units: number; freeUnits: number; unit: 'job' | 'minute'; paidTokens: number }>;
  rows: UsageRow[];
}

/** Largest .rvt the server accepts (F1). */
export const MAX_UPLOAD_MB = 200;

/** A rule set the user can pick: the built-in Default or an uploaded file. */
export interface RuleSetInfo {
  name: string;
  version: string;
  ruleCount: number;
  builtIn: boolean;
  /** null for the built-in one. */
  uploadedAt: string | null;
}

/** POST /api/rule-sets: the stored rule set, whether it replaced one of the same name, and the parser's notes. */
export interface RuleSetAnswer {
  ruleSet: RuleSetInfo;
  replaced: boolean;
  notes: string[];
}

/** A refused rule file: the error and the engine's messages for each problem. */
export interface RuleSetRefusal {
  error: string;
  problems: string[];
}

/** POST /api/models/:id/scans/import: the stored desktop scan. */
export interface ImportAnswer {
  scanId: number;
}

/** Largest desktop ScanResult the server imports. */
export const MAX_IMPORT_MB = 50;
