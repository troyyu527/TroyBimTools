/** The engine's ScanResult (schema 2) as TypeScript types, and its validation against scan-result.schema.json. */
import { Ajv } from 'ajv';
import schema from './scan-result.schema.json' with { type: 'json' };

export type Severity = 'critical' | 'warning' | 'info';

export type IssueKind =
  | 'missingParameter' | 'missingValue' | 'invalidFormat' | 'notAllowed' | 'outOfRange' | 'noType'
  | 'duplicateMark' | 'revitWarning' | 'importedCad' | 'inPlaceFamily' | 'unplacedRoom' | 'notEnclosedRoom'
  | 'openEnd' | 'notOnCircuit';

export interface Issue {
  ruleId: string;
  kind: IssueKind;
  severity: Severity;
  elementId: number;
  /** Revit UniqueId: the Viewer's externalId. */
  uniqueId: string;
  category: string;
  familyName: string | null;
  typeName: string | null;
  levelName: string | null;
  typeId: number | null;
  parameterName: string | null;
  parameterKey: string | null;
  isTypeParameter: boolean;
  value: string | null;
  message: string;
  detail: string | null;
}

export interface RuleProblem {
  ruleId: string | null;
  source: string;
  message: string;
}

export interface ScanResult {
  schemaVersion: 2;
  modelTitle: string;
  revitVersion: string;
  scope: string;
  ruleSetName: string;
  ruleSetVersion: string;
  startedUtc: string;
  durationMs: number;
  elementCount: number;
  score: number;
  counts: Record<Severity, number>;
  issues: Issue[];
  ruleProblems: RuleProblem[];
}

export type Validation = { ok: true; result: ScanResult } | { ok: false; errors: string[] };

const validate = new Ajv({ allErrors: true }).compile<ScanResult>(schema);

/** Checks parsed JSON against the shared schema; errors read like "/issues/3/severity must be equal to one of the allowed values". */
export function validateScanResult(json: unknown): Validation {
  if (validate(json)) {
    return { ok: true, result: json };
  }
  return { ok: false, errors: (validate.errors ?? []).slice(0, 20).map((e) => `${e.instancePath || '/'} ${e.message ?? 'is invalid'}`) };
}
