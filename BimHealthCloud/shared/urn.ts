/** Model Derivative and the Viewer name a model by its OSS object id, base64url-encoded without padding. */
export function toUrn(objectId: string): string {
  return btoa(objectId).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export function fromUrn(urn: string): string {
  const base64 = urn.replace(/-/g, '+').replace(/_/g, '/');
  return atob(base64 + '='.repeat((4 - (base64.length % 4)) % 4));
}
