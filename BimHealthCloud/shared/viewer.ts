/** The Viewer's token answer (GET /api/viewer-token) and the pinned APS Viewer version. */
export interface ViewerToken {
  accessToken: string;
  expiresInSeconds: number;
}

/** APS Viewer 7.x, pinned (7.131.1 was current on 2026-11-17; v8 is a preview until 2027-02-01). */
export const VIEWER_VERSION = '7.131';
