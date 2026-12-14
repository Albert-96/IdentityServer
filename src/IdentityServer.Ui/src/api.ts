export interface Interaction {
  stage?: 'discover' | 'organization' | 'credentials' | 'secondFactor' | 'consent' | 'redirect';
  organization?: string;
  csrfToken?: string;
  tenantId?: string;
  providers?: ProviderChoice[];
  client?: string;
  scopes?: string[];
  next?: string;
  message?: string;
  error?: string;
  fields?: Record<string, string>;
  clientId?: string;
  clientSecret?: string;
  auditRecoveryId?: string;
}

export interface ProviderChoice {
  id: string;
  name: string;
}

export class RequestFailure extends Error {
  constructor(readonly status: number, readonly payload: Interaction) {
    super(payload.message ?? 'We couldn’t complete that request. Try again shortly.');
  }
}

export async function readInteraction(path: string): Promise<Interaction> {
  return readResponse(await fetch(path, { credentials: 'same-origin', cache: 'no-store' }));
}

export async function submitInteraction(path: string, csrfToken: string, body: object): Promise<Interaction> {
  return readResponse(await submitJson(path, csrfToken, body));
}

export function submitJson(path: string, csrfToken: string, body: object, method: 'POST' | 'PUT' = 'POST'): Promise<Response> {
  return fetch(path, {
    method,
    credentials: 'same-origin',
    cache: 'no-store',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': csrfToken },
    body: JSON.stringify(body),
  });
}

async function readResponse(response: Response): Promise<Interaction> {
  const payload: Interaction = await response.json().catch(() => ({}));
  if (!response.ok) {
    throw new RequestFailure(response.status, payload);
  }
  return payload;
}
