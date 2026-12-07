import { TestBed } from '@angular/core/testing';
import { providePrimeNG } from 'primeng/config';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AccountExperience } from './account-experience';
import { IdentityServer, browserLocation } from './sign-in';

const tenantId = 'b03442e6-196e-4e55-92e2-b3e90098a1c4';
const action = { tenantId, userId: 'def6905c-5a01-4587-8ffa-541725b45a51',
  operationId: '4dfec91a-da5a-42fa-a499-b4d8bad144c9', proof: 'opaque-fixture-proof' };

describe('account screens', () => {
  beforeEach(() => {
    history.replaceState(null, '', '/account');
    TestBed.configureTestingModule({ providers: [providePrimeNG()] });
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    history.replaceState(null, '', '/');
    vi.unstubAllGlobals();
  });

  it('renders a tenant-scoped invitation with separate local and external controls', async () => {
    setActionPath('/account/invite', 0);
    const requests = mockFetch({
      '/api/u2/account': { csrfToken: 'csrf', signedIn: false },
      '/api/u2/account/invite': { stage: 'ready', providers: [{ id: 'provider', name: 'organization.test' }] },
    });
    const fixture = TestBed.createComponent(AccountExperience);
    await render(fixture);
    const input: HTMLInputElement = fixture.nativeElement.querySelector('#invite-password');
    expect(input.autocomplete).toBe('new-password');
    expect(fixture.nativeElement.querySelector('[data-testid="invite-federated-provider"]').textContent.trim())
      .toBe('Continue with organization.test');
    expect(requests.mock.calls[1][1]?.body).toBe(JSON.stringify(action));
    expect(window.location.hash).toBe('');
  });

  it('checks reset status without resending either the password or action proof after a lost response', async () => {
    setActionPath('/account/action', 1);
    const requests = mockFetch({
      '/api/u2/account': { csrfToken: 'csrf', signedIn: false },
      '/api/u2/account/recovery/verify': { stage: 'verified', capability: 'protected-attempt' },
      '/api/u2/account/recovery/complete': () => { throw new Error('connection closed'); },
      '/api/u2/account/recovery/status': { stage: 'complete' },
    });
    const fixture = TestBed.createComponent(AccountExperience);
    await render(fixture);
    fixture.componentInstance.password = 'synthetic new password';
    await fixture.componentInstance.completeReset();
    expect(fixture.componentInstance.password).toBe('');
    expect(fixture.componentInstance.state).toBe('pending');
    await fixture.componentInstance.checkReset();
    expect(JSON.parse(requests.mock.calls[3][1]!.body as string)).toEqual({ tenantId, capability: 'protected-attempt' });
    expect(fixture.nativeElement.querySelector('[role="status"]').textContent).toContain('Your password was reset');
  });

  it('uses the specific email proof purpose and an accessible confirmation status', async () => {
    setActionPath('/account/action', 3);
    const requests = mockFetch({
      '/api/u2/account': { csrfToken: 'csrf', signedIn: false },
      '/api/u2/account/email/confirm': { stage: 'confirmed' },
    });
    const fixture = TestBed.createComponent(AccountExperience);
    await render(fixture);
    expect(fixture.nativeElement.querySelector('h1').textContent).toContain('Confirm email change');
    await fixture.componentInstance.confirmEmail();
    expect(JSON.parse(requests.mock.calls[1][1]!.body as string)).toEqual({ action, oldAddress: false });
    const status = fixture.nativeElement.querySelector('[data-testid="account-status"]');
    expect(status.getAttribute('role')).toBe('status');
    expect(status.getAttribute('tabindex')).toBe('-1');
  });

  it('renders only the available account controls and hides privacy when policy is unavailable', async () => {
    mockFetch({
      '/api/u2/account': { csrfToken: 'csrf', signedIn: true, tenantId, email: 'person@example.test', methods: [],
        hasLocalCredential: true, privacyReady: false },
      '/api/u2/account/grants': { grants: [{ grantId: 'grant', clientId: 'fixture', scopes: ['openid'], revoked: false }] },
      '/api/u2/account/sessions': { sessions: [{ sessionId: 'session', current: true }] },
    });
    const fixture = TestBed.createComponent(AccountExperience);
    await render(fixture);
    expect(fixture.nativeElement.querySelector('[data-testid="account-revoke-grant"]')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('[data-testid="account-revoke-session"]')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('[data-testid="account-privacy-erase"]')).toBeNull();
    expect(fixture.nativeElement.querySelector('[data-testid="account-password-reset"]').getAttribute('href'))
      .toBe('/account/action?tenant=' + tenantId);
  });

  it('moves to the verification stage and clears the provided one-time code', async () => {
    TestBed.overrideProvider(browserLocation, { useValue: {
      pathname: '/signin', search: '?flow=4dfec91a-da5a-42fa-a499-b4d8bad144c9', assign: vi.fn(),
    } });
    const path = '/api/u1/signin/4dfec91a-da5a-42fa-a499-b4d8bad144c9';
    const requests = mockFetch({
      [path]: { csrfToken: 'csrf', stage: 'secondFactor' },
      '/api/u2/signin/4dfec91a-da5a-42fa-a499-b4d8bad144c9/factor': { stage: 'consent', client: 'Fixture', scopes: ['openid'] },
    });
    const fixture = TestBed.createComponent(IdentityServer);
    await render(fixture);
    expect(fixture.nativeElement.querySelector('h1').textContent).toContain('Verify your sign-in');
    fixture.componentInstance.factorCode = '123456';
    await fixture.componentInstance.submitFactor();
    expect(fixture.componentInstance.factorCode).toBe('');
    expect(JSON.parse(requests.mock.calls[1][1]!.body as string)).toEqual({ method: 'totp', code: '123456' });
    expect(fixture.nativeElement.querySelector('h1').textContent).toContain('Review access');
  });
});

async function render(fixture: { componentInstance: AccountExperience | IdentityServer; detectChanges(): void; whenStable(): Promise<unknown> }): Promise<void> {
  fixture.detectChanges();
  await vi.waitFor(() => {
    const component = fixture.componentInstance;
    expect(component instanceof AccountExperience ? component.busy : component.pending).toBe(false);
  });
  await fixture.whenStable();
  fixture.detectChanges();
}

function setActionPath(path: string, kind: number): void {
  history.replaceState(null, '', `${path}#${encodeURIComponent(JSON.stringify({ kind, action }))}`);
}

function mockFetch(responses: Record<string, object | (() => never)>) {
  const fetch = vi.fn(async (path: string, _options?: RequestInit) => {
    const response = responses[path];
    if (typeof response === 'function') return response();
    if (!response) throw new Error('Unexpected request to ' + path);
    return new Response(JSON.stringify(response), { status: 200 });
  });
  vi.stubGlobal('fetch', fetch);
  return fetch;
}
