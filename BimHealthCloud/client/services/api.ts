/** Calls to this app's own server (/api); the browser never talks to APS except through the Viewer. */
import type { Job, ModelDetail, ModelSummary, ScanDetail, UploadAnswer, UsageReport } from '../../shared/api.ts';
import type { HealthAnswer } from '../../shared/health.ts';
import type { ViewerToken } from '../../shared/viewer.ts';

/** The server's own message ({ error }) when it sent one, else the HTTP status. */
async function call<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, init);
  if (!response.ok) {
    const body = (await response.json().catch(() => null)) as { error?: string; message?: string } | null;
    throw new Error(body?.error ?? body?.message ?? `HTTP ${response.status}`);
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
export const startScan = (modelId: number) => post<{ jobId: number }>(`/api/models/${modelId}/scans`);
export const resumeJob = (jobId: number) => post<Job>(`/api/jobs/${jobId}/resume`);

/** Sends the file as the raw body; the server answers once it is in OSS and the job has started. */
export const uploadModel = (file: File, ruleSet = 'Default') =>
  call<UploadAnswer>(`/api/models?name=${encodeURIComponent(file.name)}&ruleSet=${encodeURIComponent(ruleSet)}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/octet-stream' },
    body: file,
  });
