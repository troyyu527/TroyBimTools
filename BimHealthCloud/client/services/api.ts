/** Calls to this app's own server (/api); the browser never talks to APS except through the Viewer. */
import type { HealthAnswer } from '../../shared/health.ts';

export async function getHealth(): Promise<HealthAnswer> {
  const response = await fetch('/api/health');
  if (!response.ok) {
    throw new Error(`HTTP ${response.status}`);
  }
  return (await response.json()) as HealthAnswer;
}
