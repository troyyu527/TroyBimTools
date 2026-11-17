/** The server's health answer (GET /api/health), shared by client and server. */
export type ApsStatus = 'configured' | 'not configured';

export interface HealthAnswer {
  ok: true;
  aps: ApsStatus;
}
