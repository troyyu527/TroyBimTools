/**
 * The app's SQLite database (Node's built-in node:sqlite): models, versions, jobs, scans with their issues,
 * and the usage log. Synchronous and small; `createStore(':memory:')` gives tests a fresh database.
 */
import { readFileSync } from 'node:fs';
import { DatabaseSync, type SQLInputValue } from 'node:sqlite';
import type { Job, ModelDetail, ModelSummary, RuleSetInfo, ScanDetail, ScanSummary, Stage, UsageRow, Version } from '../../shared/api.ts';
import type { JobState } from '../../shared/jobState.ts';
import type { PaidApi } from '../../shared/rates.ts';
import type { Issue, ScanResult } from '../../shared/scanResult.ts';

const SCHEMA = new URL('../../db/schema.sql', import.meta.url);

/** A job with the fields only the runner needs. */
export interface JobRecord extends Job {
  stageStartedAt: string | null;
  attempts: number;
  workItemId: string | null;
  usageId: number | null;
}

export interface VersionRecord extends Version {
  modelId: number;
  /** The model's file name. */
  modelName: string;
  sha256: string;
  objectKey: string;
}

export type JobChange = Partial<Pick<JobRecord,
  'state' | 'blockedFrom' | 'stageStartedAt' | 'attempts' | 'workItemId' | 'usageId' | 'error' | 'stageMs'>>;

export interface Store {
  /** The model with this file name (created if new) and the version with these bytes (created if new). */
  addVersion(input: { name: string; sha256: string; objectKey: string; urn: string; size: number }, now: string): { version: VersionRecord; reused: boolean };
  findVersion(name: string, sha256: string): VersionRecord | null;
  version(id: number): VersionRecord | null;
  latestVersion(modelId: number): VersionRecord | null;
  markTranslated(versionId: number): void;

  createJob(versionId: number, ruleSet: string, now: string): JobRecord;
  job(id: number): JobRecord | null;
  updateJob(id: number, change: JobChange, now: string): JobRecord;
  /** Jobs the runner still has to work on (after a restart too). */
  jobsInStates(states: readonly JobState[]): JobRecord[];

  /** Stores a validated result and its issues in one transaction; returns the scan's id. */
  saveScan(input: { modelId: number; versionId: number | null; jobId: number | null; source: 'cloud' | 'desktop'; result: ScanResult }, now: string): number;
  scan(id: number): ScanDetail | null;
  /** A model's scan from this source that started at this time (an import seen before). */
  findScan(modelId: number, source: 'cloud' | 'desktop', startedUtc: string): number | null;

  models(): ModelSummary[];
  model(id: number): ModelDetail | null;

  /** Adds an uploaded rule set, or replaces the one with the same name (any case). */
  saveRuleSet(input: { name: string; version: string; ruleCount: number; content: string }, now: string): { ruleSet: RuleSetInfo; replaced: boolean };
  /** Uploaded rule sets by name. */
  ruleSets(): RuleSetInfo[];
  ruleSetContent(name: string): string | null;

  addUsage(input: { api: PaidApi; jobId: number | null; units: number; reference: string | null }, now: string): number;
  /** Replaces the estimate with the measured units. */
  settleUsage(id: number, units: number): void;
  usageSince(fromIso: string): UsageRow[];

  close(): void;
}

export function createStore(path: string): Store {
  const db = new DatabaseSync(path);
  db.exec('PRAGMA foreign_keys = ON');
  db.exec(readFileSync(SCHEMA, 'utf8'));

  const one = <T>(sql: string, ...params: SQLInputValue[]) => (db.prepare(sql).get(...params) as T | undefined) ?? null;
  const all = <T>(sql: string, ...params: SQLInputValue[]) => db.prepare(sql).all(...params) as T[];
  const run = (sql: string, ...params: SQLInputValue[]) => db.prepare(sql).run(...params);

  function transaction<T>(work: () => T): T {
    db.exec('BEGIN');
    try {
      const result = work();
      db.exec('COMMIT');
      return result;
    } catch (error) {
      db.exec('ROLLBACK');
      throw error;
    }
  }

  const VERSION_SQL = `
    SELECT v.id, v.model_id AS modelId, m.name AS modelName, v.sha256, v.object_key AS objectKey, v.urn, v.size, v.translated,
           v.uploaded_at AS uploadedAt
    FROM versions v JOIN models m ON m.id = v.model_id`;
  const toVersion = (row: (Omit<VersionRecord, 'translated'> & { translated: number }) | null): VersionRecord | null =>
    row && { ...row, translated: row.translated === 1 };

  const JOB_SQL = `
    SELECT j.id, v.model_id AS modelId, j.version_id AS versionId, j.rule_set AS ruleSet, j.state, j.blocked_from AS blockedFrom,
           j.error, j.stage_ms AS stageMs, (SELECT s.id FROM scans s WHERE s.job_id = j.id) AS scanId,
           j.created_at AS createdAt, j.updated_at AS updatedAt, j.stage_started_at AS stageStartedAt, j.attempts,
           j.work_item_id AS workItemId, j.usage_id AS usageId
    FROM jobs j JOIN versions v ON v.id = j.version_id`;
  const toJob = (row: (Omit<JobRecord, 'stageMs'> & { stageMs: string }) | null): JobRecord | null =>
    row && { ...row, stageMs: JSON.parse(row.stageMs) as Partial<Record<Stage, number>> };

  const SCAN_SQL = `
    SELECT id, model_id AS modelId, version_id AS versionId, job_id AS jobId, source, rule_set_name AS ruleSetName,
           started_utc AS startedUtc, duration_ms AS durationMs, element_count AS elementCount, score, critical, warning, info,
           revit_version AS revitVersion, rule_set_version AS ruleSetVersion, rule_problems AS ruleProblems
    FROM scans`;
  type ScanRow = Omit<ScanSummary, 'counts'> & { critical: number; warning: number; info: number; revitVersion: string; ruleSetVersion: string; ruleProblems: string };
  const toSummary = ({ critical, warning, info, revitVersion: _r, ruleSetVersion: _v, ruleProblems: _p, ...rest }: ScanRow): ScanSummary =>
    ({ ...rest, counts: { critical, warning, info } });

  const store: Store = {
    addVersion(input, now) {
      return transaction(() => {
        run('INSERT INTO models (name, created_at) VALUES (?, ?) ON CONFLICT (name) DO NOTHING', input.name, now);
        const existing = store.findVersion(input.name, input.sha256);
        if (existing) {
          return { version: existing, reused: true };
        }
        const { id: modelId } = one<{ id: number }>('SELECT id FROM models WHERE name = ?', input.name)!;
        const { lastInsertRowid } = run(
          'INSERT INTO versions (model_id, sha256, object_key, urn, size, uploaded_at) VALUES (?, ?, ?, ?, ?, ?)',
          modelId, input.sha256, input.objectKey, input.urn, input.size, now);
        return { version: store.version(Number(lastInsertRowid))!, reused: false };
      });
    },

    findVersion: (name, sha256) =>
      toVersion(one(`${VERSION_SQL} WHERE v.sha256 = ? AND m.name = ?`, sha256, name)),
    version: (id) => toVersion(one(`${VERSION_SQL} WHERE v.id = ?`, id)),
    latestVersion: (modelId) => toVersion(one(`${VERSION_SQL} WHERE v.model_id = ? ORDER BY v.id DESC LIMIT 1`, modelId)),
    markTranslated(versionId) {
      run('UPDATE versions SET translated = 1 WHERE id = ?', versionId);
    },

    createJob(versionId, ruleSet, now) {
      const { lastInsertRowid } = run(
        `INSERT INTO jobs (version_id, rule_set, state, stage_started_at, created_at, updated_at) VALUES (?, ?, 'uploaded', ?, ?, ?)`,
        versionId, ruleSet, now, now, now);
      return store.job(Number(lastInsertRowid))!;
    },

    job: (id) => toJob(one(`${JOB_SQL} WHERE j.id = ?`, id)),

    updateJob(id, change, now) {
      const columns: Record<keyof JobChange, string> = {
        state: 'state', blockedFrom: 'blocked_from', stageStartedAt: 'stage_started_at', attempts: 'attempts',
        workItemId: 'work_item_id', usageId: 'usage_id', error: 'error', stageMs: 'stage_ms',
      };
      const sets: string[] = ['updated_at = ?'];
      const values: SQLInputValue[] = [now];
      for (const [key, value] of Object.entries(change) as [keyof JobChange, unknown][]) {
        sets.push(`${columns[key]} = ?`);
        values.push(key === 'stageMs' ? JSON.stringify(value) : (value as SQLInputValue));
      }
      run(`UPDATE jobs SET ${sets.join(', ')} WHERE id = ?`, ...values, id);
      return store.job(id)!;
    },

    jobsInStates(states) {
      if (states.length === 0) {
        return [];
      }
      return all<Parameters<typeof toJob>[0] & object>(`${JOB_SQL} WHERE j.state IN (${states.map(() => '?').join(', ')}) ORDER BY j.id`, ...states)
        .map((row) => toJob(row)!);
    },

    saveScan({ modelId, versionId, jobId, source, result }, now) {
      return transaction(() => {
        const { lastInsertRowid } = run(
          `INSERT INTO scans (model_id, version_id, job_id, source, rule_set_name, rule_set_version, revit_version, started_utc,
                              duration_ms, element_count, score, critical, warning, info, rule_problems, stored_at)
           VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`,
          modelId, versionId, jobId, source, result.ruleSetName, result.ruleSetVersion, result.revitVersion, result.startedUtc,
          result.durationMs, result.elementCount, result.score, result.counts.critical, result.counts.warning, result.counts.info,
          JSON.stringify(result.ruleProblems), now);
        const scanId = Number(lastInsertRowid);
        const insert = db.prepare(
          `INSERT INTO issues (scan_id, rule_id, kind, severity, element_id, unique_id, category, family_name, type_name, level_name,
                               type_id, parameter_name, parameter_key, is_type_parameter, value, message, detail)
           VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`);
        for (const i of result.issues) {
          insert.run(scanId, i.ruleId, i.kind, i.severity, i.elementId, i.uniqueId, i.category, i.familyName, i.typeName, i.levelName,
            i.typeId, i.parameterName, i.parameterKey, i.isTypeParameter ? 1 : 0, i.value, i.message, i.detail);
        }
        return scanId;
      });
    },

    scan(id) {
      const row = one<ScanRow>(`${SCAN_SQL} WHERE id = ?`, id);
      if (!row) {
        return null;
      }
      const issues = all<Omit<Issue, 'isTypeParameter'> & { isTypeParameter: number }>(
        `SELECT rule_id AS ruleId, kind, severity, element_id AS elementId, unique_id AS uniqueId, category, family_name AS familyName,
                type_name AS typeName, level_name AS levelName, type_id AS typeId, parameter_name AS parameterName,
                parameter_key AS parameterKey, is_type_parameter AS isTypeParameter, value, message, detail
         FROM issues WHERE scan_id = ? ORDER BY rowid`, id)
        .map((i) => ({ ...i, isTypeParameter: i.isTypeParameter === 1 }));
      return { ...toSummary(row), revitVersion: row.revitVersion, ruleSetVersion: row.ruleSetVersion, ruleProblems: JSON.parse(row.ruleProblems), issues };
    },

    findScan: (modelId, source, startedUtc) =>
      one<{ id: number }>('SELECT id FROM scans WHERE model_id = ? AND source = ? AND started_utc = ? ORDER BY id LIMIT 1',
        modelId, source, startedUtc)?.id ?? null,

    saveRuleSet({ name, version, ruleCount, content }, now) {
      return transaction(() => {
        const replaced = one('SELECT id FROM rule_sets WHERE name = ?', name) !== null;
        run(`INSERT INTO rule_sets (name, version, rule_count, content, uploaded_at) VALUES (?, ?, ?, ?, ?)
             ON CONFLICT (name) DO UPDATE SET name = excluded.name, version = excluded.version, rule_count = excluded.rule_count,
               content = excluded.content, uploaded_at = excluded.uploaded_at`, name, version, ruleCount, content, now);
        return { ruleSet: store.ruleSets().find((r) => r.name === name)!, replaced };
      });
    },

    ruleSets: () =>
      all<Omit<RuleSetInfo, 'builtIn'>>(
        'SELECT name, version, rule_count AS ruleCount, uploaded_at AS uploadedAt FROM rule_sets ORDER BY name COLLATE NOCASE')
        .map((r) => ({ ...r, builtIn: false })),

    ruleSetContent: (name) => one<{ content: string }>('SELECT content FROM rule_sets WHERE name = ?', name)?.content ?? null,

    models() {
      return all<{ id: number; name: string; createdAt: string }>('SELECT id, name, created_at AS createdAt FROM models ORDER BY name')
        .map((m) => ({
          ...m,
          latestScan: ((r) => (r ? toSummary(r) : null))(one<ScanRow>(`${SCAN_SQL} WHERE model_id = ? ORDER BY started_utc DESC, id DESC LIMIT 1`, m.id)),
          latestJob: toJob(one(`${JOB_SQL} WHERE v.model_id = ? ORDER BY j.id DESC LIMIT 1`, m.id)),
        }));
    },

    model(id) {
      const summary = store.models().find((m) => m.id === id);
      if (!summary) {
        return null;
      }
      const versions = all<Parameters<typeof toVersion>[0] & object>(`${VERSION_SQL} WHERE v.model_id = ? ORDER BY v.id`, id)
        .map((row) => { const { modelId: _m, modelName: _n, sha256: _s, objectKey: _k, ...v } = toVersion(row)!; return v; });
      const scans = all<ScanRow>(`${SCAN_SQL} WHERE model_id = ? ORDER BY started_utc, id`, id).map(toSummary);
      return { ...summary, versions, scans };
    },

    addUsage({ api, jobId, units, reference }, now) {
      const { lastInsertRowid } = run('INSERT INTO usage (at, api, job_id, units, estimated, reference) VALUES (?, ?, ?, ?, 1, ?)',
        now, api, jobId, units, reference);
      return Number(lastInsertRowid);
    },

    settleUsage(id, units) {
      run('UPDATE usage SET units = ?, estimated = 0 WHERE id = ?', units, id);
    },

    usageSince(fromIso) {
      return all<Omit<UsageRow, 'estimated'> & { estimated: number }>(
        'SELECT id, at, api, job_id AS jobId, units, estimated, reference FROM usage WHERE at >= ? ORDER BY at, id', fromIso)
        .map((r) => ({ ...r, estimated: r.estimated === 1 }));
    },

    close: () => db.close(),
  };
  return store;
}
