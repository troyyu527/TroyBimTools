/** Model Derivative: translate an uploaded model to SVF2 for the Viewer and read the translation's progress. */
import { ModelDerivativeClient, OutputType, View } from '@aps_sdk/model-derivative';
import type { ApsAuth } from './apsAuth.ts';
import { quietSdkManager } from './sdk.ts';

export interface Translation {
  /** "pending" | "inprogress" | "success" | "failed" | "timeout" (Model Derivative's manifest status). */
  status: string;
  /** e.g. "complete" or "45% complete". */
  progress: string;
  /** The manifest's error and warning messages (why a translation failed). */
  messages: string[];
}

export interface ModelDerivative {
  /** Starts an SVF2 translation (3D views only: the issues are elements in 3D). Paid per job beyond the free tier. */
  translate(urn: string): Promise<void>;
  /** The manifest's status; null while Model Derivative has no manifest for the model yet. */
  translation(urn: string): Promise<Translation | null>;
}

interface ManifestNode {
  messages?: { type?: string; code?: string; message?: string | string[] }[];
  derivatives?: ManifestNode[];
  children?: ManifestNode[];
}

/** Error and warning messages anywhere in a manifest, each once: "code: text". */
export function manifestMessages(node: ManifestNode): string[] {
  const found = new Set<string>();
  const visit = (n: ManifestNode) => {
    for (const m of n.messages ?? []) {
      if (m.type === 'error' || m.type === 'warning') {
        const text = Array.isArray(m.message) ? m.message.join(' ') : m.message ?? '';
        found.add([m.code, text].filter(Boolean).join(': '));
      }
    }
    [...(n.derivatives ?? []), ...(n.children ?? [])].forEach(visit);
  };
  visit(node);
  return [...found].slice(0, 5);
}

export function createModelDerivative(auth: ApsAuth, client = new ModelDerivativeClient({ sdkManager: quietSdkManager() })): ModelDerivative {
  const token = async () => (await auth.getToken(['data:read', 'data:write', 'data:create'])).accessToken;

  return {
    async translate(urn) {
      await client.startJob(
        { input: { urn }, output: { formats: [{ type: OutputType.Svf2, views: [View._3d] }] } },
        { accessToken: await token() },
      );
    },

    async translation(urn) {
      try {
        const manifest = await client.getManifest(urn, { accessToken: await token() });
        return { status: manifest.status, progress: manifest.progress, messages: manifestMessages(manifest as ManifestNode) };
      } catch (error) {
        const status = (error as { axiosError?: { response?: { status?: number } } }).axiosError?.response?.status;
        if (status === 404) {
          return null;
        }
        throw error;
      }
    },
  };
}
