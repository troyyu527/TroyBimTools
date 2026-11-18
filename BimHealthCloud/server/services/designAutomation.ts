/**
 * Design Automation v3 REST calls (Autodesk has no Node SDK for it): nickname, app bundle, activity,
 * work item. Every call uses a 2-legged token with the code:all scope.
 */
import { readFile } from 'node:fs/promises';
import type { ApsAuth } from './apsAuth.ts';

export const DA_BASE = 'https://developer.api.autodesk.com/da/us-east/v3';

export interface ActivitySpec {
  id: string;
  engine: string;
  /** Fully qualified bundle ids, e.g. "nick.HealthBundle+prod". */
  appbundles: string[];
  commandLine: string[];
  parameters: Record<string, { verb: 'get' | 'put'; localName: string; description?: string; required?: boolean }>;
  description?: string;
}

export interface WorkItemArgument {
  url: string;
  verb?: 'get' | 'put';
  headers?: Record<string, string>;
}

export interface WorkItemStatus {
  id: string;
  /** pending | inprogress | success | failedLimitDataSize | failedLimitProcessingTime | failedDownload | failedInstructions | failedUpload | cancelled ... */
  status: string;
  reportUrl?: string;
  stats?: Record<string, string | number>;
}

/** Thrown for a non-2xx answer; `status` lets callers handle 404 and 409. */
export class DaError extends Error {
  readonly status: number;
  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

export interface DesignAutomation {
  nickname(): Promise<string>;
  /** Sets the nickname; refused (409) when it's taken or the app already owns bundles or activities. */
  setNickname(nickname: string): Promise<void>;
  engines(): Promise<string[]>;
  /** Creates the bundle or a new version of it, uploads the zip and points `alias` at that version. */
  publishBundle(id: string, engine: string, zipPath: string, alias: string): Promise<number>;
  /** Creates the activity or a new version of it and points `alias` at that version. */
  publishActivity(spec: ActivitySpec, alias: string): Promise<number>;
  startWorkItem(activityId: string, args: Record<string, WorkItemArgument>): Promise<string>;
  workItem(id: string): Promise<WorkItemStatus>;
}

export function createDesignAutomation(auth: ApsAuth, fetchFn: typeof fetch = fetch): DesignAutomation {
  async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
    const { accessToken } = await auth.getToken(['code:all']);
    const response = await fetchFn(`${DA_BASE}${path}`, {
      method,
      headers: { Authorization: `Bearer ${accessToken}`, ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    const text = await response.text();
    if (!response.ok) {
      throw new DaError(response.status, `Design Automation ${method} ${path}: HTTP ${response.status} ${text.slice(0, 500)}`);
    }
    return (text ? JSON.parse(text) : undefined) as T;
  }

  /** POST to create; on 409 (exists) POST a new version instead. */
  async function createOrVersion<T>(collection: string, id: string, body: Record<string, unknown>): Promise<T> {
    try {
      return await call<T>('POST', `/${collection}`, { id, ...body });
    } catch (error) {
      if (!(error instanceof DaError) || error.status !== 409) {
        throw error;
      }
      return call<T>('POST', `/${collection}/${encodeURIComponent(id)}/versions`, body);
    }
  }

  async function pointAlias(collection: string, id: string, alias: string, version: number): Promise<void> {
    try {
      await call('POST', `/${collection}/${encodeURIComponent(id)}/aliases`, { id: alias, version });
    } catch (error) {
      if (!(error instanceof DaError) || error.status !== 409) {
        throw error;
      }
      await call('PATCH', `/${collection}/${encodeURIComponent(id)}/aliases/${alias}`, { version });
    }
  }

  return {
    nickname: () => call<string>('GET', '/forgeapps/me'),

    async setNickname(nickname) {
      await call('PATCH', '/forgeapps/me', { nickname });
    },

    async engines() {
      const all: string[] = [];
      let page: string | undefined;
      do {
        const result = await call<{ data: string[]; paginationToken?: string }>('GET', `/engines${page ? `?page=${encodeURIComponent(page)}` : ''}`);
        all.push(...result.data);
        page = result.paginationToken;
      } while (page);
      return all;
    },

    async publishBundle(id, engine, zipPath, alias) {
      const created = await createOrVersion<{ version: number; uploadParameters: { endpointURL: string; formData: Record<string, string> } }>(
        'appbundles', id, { engine, description: 'BIM Health Cloud bundle' });
      const form = new FormData();
      for (const [key, value] of Object.entries(created.uploadParameters.formData)) {
        form.append(key, value);
      }
      form.append('file', new Blob([await readFile(zipPath)]), 'HealthBundle.zip'); // the file must be the last field
      const upload = await fetchFn(created.uploadParameters.endpointURL, { method: 'POST', body: form });
      if (!upload.ok) {
        throw new DaError(upload.status, `App bundle upload: HTTP ${upload.status} ${(await upload.text()).slice(0, 300)}`);
      }
      await pointAlias('appbundles', id, alias, created.version);
      return created.version;
    },

    async publishActivity(spec, alias) {
      const { id, ...body } = spec;
      const created = await createOrVersion<{ version: number }>('activities', id, body);
      await pointAlias('activities', id, alias, created.version);
      return created.version;
    },

    async startWorkItem(activityId, args) {
      const created = await call<{ id: string }>('POST', '/workitems', { activityId, arguments: args });
      return created.id;
    },

    workItem: (id) => call<WorkItemStatus>('GET', `/workitems/${id}`),
  };
}
