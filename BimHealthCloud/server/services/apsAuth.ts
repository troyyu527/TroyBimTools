/** 2-legged APS tokens (Client Credentials), cached per scope set until shortly before they expire. */
import { AuthenticationClient, type Scopes } from '@aps_sdk/authentication';
import type { ApsConfig } from '../config.ts';
import { quietSdkManager } from './sdk.ts';

export interface ApsToken {
  accessToken: string;
  /** Epoch milliseconds. */
  expiresAt: number;
}

/** What getToken needs from Autodesk: one token request (the SDK in production, a fake in tests). */
export type TokenRequest = (scopes: Scopes[]) => Promise<{ access_token: string; expires_in: number }>;

export interface ApsAuth {
  getToken(scopes: Scopes[]): Promise<ApsToken>;
}

/** A token is renewed this long before it expires, so a call never starts with a token about to lapse. */
const RENEW_BEFORE_MS = 60_000;

export function createApsAuth(request: TokenRequest, now: () => number = Date.now): ApsAuth {
  const cache = new Map<string, Promise<ApsToken>>();

  return {
    async getToken(scopes) {
      const key = [...scopes].sort().join(' ');
      const cached = cache.get(key);
      if (cached) {
        const token = await cached.catch(() => null);
        if (token && token.expiresAt - RENEW_BEFORE_MS > now()) {
          return token;
        }
      }
      // one request per scope set at a time: callers that arrive meanwhile share it
      const pending = request(scopes).then((t) => ({ accessToken: t.access_token, expiresAt: now() + t.expires_in * 1000 }));
      cache.set(key, pending);
      try {
        return await pending;
      } catch (error) {
        cache.delete(key);
        throw error;
      }
    },
  };
}

/** The real token request through Autodesk's SDK. */
export function sdkTokenRequest(aps: ApsConfig): TokenRequest {
  const client = new AuthenticationClient({ sdkManager: quietSdkManager() });
  return (scopes) => client.getTwoLeggedToken(aps.clientId, aps.clientSecret, scopes);
}
