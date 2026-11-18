/** Calls to this app's own server (/api); the browser never talks to APS except through the Viewer. */
import type {
  ImportAnswer, Job, ModelDetail, ModelSummary, RuleSetAnswer, RuleSetInfo, ScanDetail, UploadAnswer, UsageReport,
} from '../../shared/api.ts';
import type { HealthAnswer } from '../../shared/health.ts';
import type { ViewerToken } from '../../shared/viewer.ts';

/** A refused request: the server's message, and for some answers a code or the problems it found. */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string | null;
  readonly problems: string[];
  constructor(status: number, message: string, code: string | null = null, problems: string[] = []) {
    super(message);
    this.status = status;
    this.code = code;
    this.problems = problems;
  }
}

/** The server's own message ({ error }) when it sent one, else the HTTP status. */
async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, init);
  if (!response.ok) {
    const body = (await response.json().catch(() => null)) as { error?: string; message?: string; code?: string; problems?: string[] } | null;
    throw new ApiError(response.status, body?.error ?? body?.message ?? `HTTP ${response.status}`, body?.code ?? null, body?.problems ?? []);
  }
  return (await response.json()) as T;
}

const post = <T>(path: string, body?: unknown) =>
  call<T>(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body ?? {}) });

export const getHealth = () => call<HealthAnswer>('/api/health');
export const getViewerToken = () => call<ViewerToken>('/api/viewer-token');
export const getModels = () => call<ModelSummary[]>('/api/models');
export const getModel = (id: number) => call<ModelDetail>(`/api/models/${id}`);
export const getJob = (id: number) => call<Job>(`/api/jobs/${id}`);
export const getScan = (id: number) => call<ScanDetail>(`/api/scans/${id}`);
export const getUsage = () => call<UsageReport>('/api/usage');
export const getRuleSets = () => call<RuleSetInfo[]>('/api/rule-sets');
export const startScan = (modelId: number, ruleSet?: string) => post<{ jobId: number }>(`/api/models/${modelId}/scans`, { ruleSet });
export const resumeJob = (jobId: number) => post<Job>(`/api/jobs/${jobId}/resume`);

/** Sends the file as the raw body; the server answers once it is in OSS and the job has started. */
export const uploadModel = (file: File, ruleSet = 'Default') =>
  call<UploadAnswer>(`/api/models?name=${encodeURIComponent(file.name)}&ruleSet=${encodeURIComponent(ruleSet)}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/octet-stream' },
    body: file,
  });

/** Sends a rule file as text (comments and trailing commas stay, as the engine reads them). */
export const uploadRuleSet = async (file: File) =>
  call<RuleSetAnswer>(`/api/rule-sets?fileName=${encodeURIComponent(file.name)}`, {
    method: 'POST',
    headers: { 'Content-Type': 'text/plain' },
    body: await file.text(),
  });

/** F10: a desktop ScanResult (.json); `anyway` imports a scan whose model title doesn't match. */
export const importScan = async (modelId: number, file: File, anyway = false) =>
  call<ImportAnswer>(`/api/models/${modelId}/scans/import${anyway ? '?anyway=1' : ''}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: await file.text(),
  });
