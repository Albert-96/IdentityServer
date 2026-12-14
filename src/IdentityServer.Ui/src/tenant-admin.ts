import { Component, signal } from '@angular/core';
import { submitJson } from './api';

@Component({ selector: 'identity-server', templateUrl: './tenant-admin.html', styleUrl: './employee-admin.css' })
export class TenantAdmin {
  readonly ready = signal(false);
  readonly busy = signal(false);
  readonly permissions = signal<string[]>([]);
  readonly mayReadAccounts = signal(false);
  readonly status = signal('Checking your tenant session…');
  readonly account = signal<{ userId: string; userName: string; status: number; credentialVersion?: number } | null>(null);
  readonly delegable = [
    { value: 'account.manage', label: 'Manage accounts' },
    { value: 'client.register', label: 'Manage client registrations' },
    { value: 'client.credentials.manage', label: 'Manage client credentials' },
    { value: 'provider.manage', label: 'Manage identity providers' },
    { value: 'consent.manage', label: 'Manage consents' },
    { value: 'tenant-admin.delegate', label: 'Delegate tenant administrator permissions' },
  ];
  private readonly operations = new WeakMap<HTMLFormElement, { fingerprint: string; id: string }>();
  private csrf = '';

  constructor() {
    void this.load();
  }

  async read(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    if (!this.ready() || this.busy()) return;
    const formData = new FormData(form);
    const user = encodeURIComponent(String(formData.get('userId')));
    this.busy.set(true);
    this.account.set(null);
    try {
      const response = await fetch(`/api/u4/tenant/users/${user}`, { cache: 'no-store', credentials: 'same-origin' });
      if (response.ok) {
        this.account.set(await response.json());
        this.status.set('Account found.');
      } else {
        this.status.set('The account is unavailable.');
      }
    } catch {
      this.status.set('The account could not be read. Try again.');
    } finally {
      this.busy.set(false);
    }
  }

  async invite(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    await this.submit('/api/u4/tenant/invitations', Object.fromEntries(new FormData(form)), 'Invitation recorded.');
  }

  async accountState(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const inputs = new FormData(form);
    const user = encodeURIComponent(String(inputs.get('userId')));
    await this.submit(`/api/u4/tenant/users/${user}/state`, {
      operationId: inputs.get('operationId'),
      command: Number(inputs.get('command')),
      expectedVersion: Number(inputs.get('expectedVersion')),
    }, 'Account operation recorded.');
  }

  async provider(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const inputs = new FormData(form);
    const provider = encodeURIComponent(String(inputs.get('providerId')));
    const current = String(inputs.get('expectedVersion'));
    await this.submit(`/api/u4/tenant/providers/${provider}`, {
      displayName: inputs.get('displayName') || null,
      authority: inputs.get('authority'),
      clientId: inputs.get('clientId'),
      secretReference: inputs.get('secretReference') || null,
      claimMapping: JSON.stringify({ email: inputs.get('emailClaim'), verified: inputs.get('verifiedClaim') }),
      enabled: inputs.get('enabled') === 'on',
      expectedVersion: current.length ? Number(current) : null,
    }, 'Provider configuration saved.');
  }

  async delegate(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const inputs = new FormData(form);
    const user = encodeURIComponent(String(inputs.get('userId')));
    const permissions = inputs.getAll('permissions').map(String);
    if (!permissions.length) {
      this.status.set('Select at least one permission.');
      return;
    }
    const fingerprint = JSON.stringify([user, permissions]);
    const prior = this.operations.get(form);
    const operationId = prior?.fingerprint === fingerprint ? prior.id : crypto.randomUUID();
    this.operations.set(form, { fingerprint, id: operationId });
    if (await this.submit(`/api/u4/tenant/users/${user}/tenant-administrator`,
      { operationId, permissions }, 'Tenant administrator permissions saved.', 'PUT')) {
      this.operations.delete(form);
    }
  }

  private async load(): Promise<void> {
    try {
      const response = await fetch('/api/u4/tenant/session', { cache: 'no-store', credentials: 'same-origin' });
      if (!response.ok) {
        this.status.set('An authorized tenant session is required.');
        return;
      }

      const { csrfToken, permissions, mayReadAccounts } = await response.json() as
        { csrfToken: string; permissions: string[]; mayReadAccounts: boolean };
      this.csrf = csrfToken;
      this.permissions.set(permissions);
      this.mayReadAccounts.set(mayReadAccounts);
      this.ready.set(true);
      this.status.set('Tenant administration is ready.');
    } catch {
      this.status.set('Could not check the tenant session. Refresh the page to try again.');
    }
  }

  private async submit(path: string, input: object, success: string, method: 'POST' | 'PUT' = 'POST'): Promise<boolean> {
    if (!this.ready() || this.busy()) return false;
    this.busy.set(true);
    try {
      const response = await submitJson(path, this.csrf, input, method);
      this.status.set(response.ok ? success : 'The operation was denied or could not be completed. Check the current record.');
      return response.ok;
    } catch {
      this.status.set('The connection was interrupted. Check the current state before retrying.');
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
