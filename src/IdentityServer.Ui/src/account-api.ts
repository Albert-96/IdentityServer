import { RequestFailure, submitJson } from './api';

export interface AccountAction {
  tenantId: string;
  userId: string;
  operationId: string;
  proof: string;
}

export interface PasskeyChallenge {
  options: string;
  challenge: string;
}

export async function readAccount<T>(path = ''): Promise<T> {
  return readResponse(await fetch(`/api/u2/account${path}`, { credentials: 'same-origin', cache: 'no-store' }));
}

export async function postAccount<T>(path: string, csrf: string, body: object): Promise<T> {
  return readResponse(await submitJson(path, csrf, body));
}

export async function readResponse<T>(response: Response): Promise<T> {
  const payload = await response.json().catch(() => ({}));
  if (!response.ok) throw new RequestFailure(response.status, payload);
  return payload as T;
}

export function webAuthnAvailable(): boolean {
  return typeof PublicKeyCredential !== 'undefined' && !!navigator.credentials &&
    typeof PublicKeyCredential.parseRequestOptionsFromJSON === 'function' &&
    typeof PublicKeyCredential.parseCreationOptionsFromJSON === 'function';
}

export async function requestPasskey(options: string, enrollment: boolean): Promise<string> {
  const parsed = JSON.parse(options);
  const credential = enrollment
    ? await navigator.credentials.create({ publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(parsed) })
    : await navigator.credentials.get({ publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(parsed) });
  if (!(credential instanceof PublicKeyCredential)) throw new Error('Passkey operation was cancelled.');
  return JSON.stringify(credential.toJSON());
}
