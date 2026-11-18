/** Calls to this app's own server (/api); the browser never talks to APS except through the Viewer. */
import type { HealthAnswer } from '../../shared/health.ts';
import type { ViewerToken } from '../../shared/viewer.ts';

async function getJson<T>(path: string): Promise<T> {
  const response = await fetch(path);
  if (!response.ok) {
    throw new Error(`HTTP ${response.status}`);
  }
  return (await response.json()) as T;
}

export const getHealth = () => getJson<HealthAnswer>('/api/health');

export const getViewerToken = () => getJson<ViewerToken>('/api/viewer-token');
