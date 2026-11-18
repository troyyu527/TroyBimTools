/** The app's OSS bucket: create it once, upload models, and hand out signed URLs (for Design Automation). */
import { OssClient, PolicyKey, Region, Access } from '@aps_sdk/oss';
import type { ApsAuth } from './apsAuth.ts';
import { quietSdkManager } from './sdk.ts';

export interface StoredObject {
  objectKey: string;
  /** OSS object id (urn:adsk.objects:os.object:<bucket>/<key>), the input to Model Derivative. */
  objectId: string;
  size: number;
}

export interface Oss {
  ensureBucket(): Promise<'created' | 'exists'>;
  upload(objectKey: string, source: string | Buffer, onProgress?: (percent: number) => void): Promise<StoredObject>;
  /** A URL Design Automation can read (get) or write (put) without a token, valid for `minutes`. */
  signedUrl(objectKey: string, access: 'read' | 'write' | 'readwrite', minutes?: number): Promise<string>;
  /** The object's bytes (for small files such as scan-result.json). */
  download(objectKey: string): Promise<Buffer>;
}

/** Uploads stay 30 days (OSS "temporary" policy, Q1.1): long enough to re-scan, then cleaned up by APS itself. */
export const BUCKET_POLICY = PolicyKey.Temporary;

const DATA_SCOPES = ['data:read', 'data:write', 'data:create', 'bucket:read', 'bucket:create'] as const;

export function createOss(auth: ApsAuth, bucketKey: string, client = new OssClient({ sdkManager: quietSdkManager() }), fetchFn: typeof fetch = fetch): Oss {
  let oss: Oss;
  const token = async () => (await auth.getToken([...DATA_SCOPES])).accessToken;

  oss = {
    async ensureBucket() {
      const accessToken = await token();
      try {
        await client.getBucketDetails(bucketKey, { accessToken });
        return 'exists';
      } catch (error) {
        if (statusOf(error) !== 404) {
          throw error;
        }
      }
      try {
        await client.createBucket(Region.Us, { bucketKey, policyKey: BUCKET_POLICY }, { accessToken });
        return 'created';
      } catch (error) {
        if (statusOf(error) === 409) {
          throw new Error(`The bucket name "${bucketKey}" is taken by another APS app. Choose another APS_BUCKET in .env.`);
        }
        throw error;
      }
    },

    async upload(objectKey, source, onProgress) {
      const details = await client.uploadObject(bucketKey, objectKey, source, { accessToken: await token(), onProgress });
      return { objectKey, objectId: details.objectId ?? '', size: details.size ?? 0 };
    },

    async signedUrl(objectKey, access, minutes = 60) {
      const signed = await client.createSignedResource(bucketKey, objectKey, {
        access: access === 'read' ? Access.Read : access === 'write' ? Access.Write : Access.ReadWrite,
        createSignedResource: { minutesExpiration: minutes, singleUse: false },
        accessToken: await token(),
      });
      return signed.signedUrl ?? '';
    },

    async download(objectKey) {
      const response = await fetchFn(await oss.signedUrl(objectKey, 'read', 5));
      if (!response.ok) {
        throw Object.assign(new Error(`Download of ${objectKey} from OSS: HTTP ${response.status}`), { response: { status: response.status } });
      }
      return Buffer.from(await response.arrayBuffer());
    },
  };
  return oss;
}

/** The HTTP status inside an SDK error (the SDK wraps axios errors), or undefined. */
export function statusOf(error: unknown): number | undefined {
  const e = error as { axiosError?: { response?: { status?: number } }; response?: { status?: number } };
  return e?.axiosError?.response?.status ?? e?.response?.status;
}
