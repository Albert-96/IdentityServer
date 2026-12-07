import { ChangeDetectorRef, Component, ElementRef, HostListener, ViewChild, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { AccountAction, PasskeyChallenge, postAccount, readAccount, requestPasskey, webAuthnAvailable } from './account-api';
import { ProviderChoice, RequestFailure, submitJson } from './api';

interface AccountView {
  csrfToken: string;
  signedIn: boolean;
  tenantId?: string;
  email?: string;
  hasLocalCredential?: boolean;
  methods?: { authenticatorId: string; method: string }[];
  providers?: ProviderChoice[];
  privacyReady?: boolean;
}

interface AccountGrant {
  grantId: string;
  clientId: string;
  displayName?: string;
  scopes: string[];
  revoked: boolean;
}

interface AccountSession {
  sessionId: string;
  authenticatedAt?: string;
  current: boolean;
}

interface AccountActionResponse {
  stage: string;
  capability?: string;
}

@Component({
  selector: 'account-experience',
  imports: [ButtonModule, FormsModule, InputTextModule, MessageModule],
  templateUrl: './account-experience.html',
  styleUrls: ['./sign-in.css', './account.css'],
})
export class AccountExperience {
  private readonly detector = inject(ChangeDetectorRef);
  private readonly path = window.location.pathname;
  private readonly parameters = new URLSearchParams(window.location.search);
  private action?: AccountAction;
  private actionKind?: number;
  private csrf = '';
  private resetCapability = '';
  private privacyCapability = '';
  private privacyRequest = '';
  private tenantId = '';
  private selectedPrivacy?: 'export' | 'erase';
  private pendingFactor?: { secret: string; challenge: string };
  @ViewChild('alert') alert?: ElementRef<HTMLElement>;
  @ViewChild('status') status?: ElementRef<HTMLElement>;

  readonly invite = this.path === '/account/invite';
  readonly actionPage = this.path === '/account/action';
  readonly passkeys = webAuthnAvailable();
  state: 'start' | 'ready' | 'verified' | 'pending' | 'complete' | 'unavailable' = 'start';
  busy = true;
  error = '';
  notice = '';
  account?: AccountView;
  providers: ProviderChoice[] = [];
  grants: AccountGrant[] = [];
  sessions: AccountSession[] = [];
  grantCursor?: string;
  sessionCursor?: string;
  password = '';
  email = '';
  factorCode = '';
  recoveryCodes: string[] = [];
  privacyAcknowledged = false;
  privacyPending = false;
  downloadable = false;
  showPrivacyConfirmation = false;

  get title(): string {
    if (this.invite) return 'Activate your account';
    if (this.actionPage) return this.actionKind === 2 || this.actionKind === 3 ? 'Confirm email change' : 'Reset your password';
    return 'Manage your account';
  }

  get setupSecret(): string {
    return this.pendingFactor?.secret ?? '';
  }

  get canCheckReset(): boolean {
    return !!this.resetCapability && (this.state === 'pending' || this.state === 'verified');
  }

  get confirmingEmail(): boolean {
    return this.actionKind === 2 || this.actionKind === 3;
  }

  get isErasure(): boolean {
    return this.selectedPrivacy === 'erase';
  }

  ngOnInit(): void {
    this.readActionLink();
    this.busy = false;
    void this.run(() => this.load());
  }

  @HostListener('window:hashchange')
  openNextAction(): void {
    if ((!this.invite && !this.actionPage) || !window.location.hash) return;
    this.action = undefined;
    this.actionKind = undefined;
    this.resetCapability = '';
    this.password = '';
    this.readActionLink();
    void this.run(() => this.loadAction());
  }

  async activate(): Promise<void> {
    const password = this.password;
    this.password = '';
    if (!this.action || !password) return this.fail('Enter a new password.');
    await this.run(async () => {
      await postAccount('/api/u2/account/invite/redeem', this.csrf, { action: this.action, password });
      this.action = undefined;
      this.state = 'complete';
      this.announce('Your account is ready. Return to your application to sign in.');
    });
  }

  async useProvider(providerId: string): Promise<void> {
    await this.run(async () => {
      const { next } = await postAccount<{ next: string }>(this.invite ? '/api/u2/federation/invite' : '/api/u2/federation/link',
        this.csrf, { providerId, action: this.invite ? this.action : undefined });
      window.location.assign(next);
    });
  }

  async requestReset(): Promise<void> {
    const email = this.email.trim();
    if (!this.tenantId || !email) return this.fail('Enter your email address.');
    await this.run(async () => {
      await this.post('/recovery', { tenantId: this.tenantId, email });
      this.announce('If we can reset this account’s password, you’ll receive an email with the next step.');
    });
  }

  async completeReset(): Promise<void> {
    const password = this.password;
    this.password = '';
    if (!this.action || !password || !this.resetCapability) return this.fail('Enter a new password.');
    this.state = 'pending';
    await this.run(async () => {
      try {
        const result = await this.post<AccountActionResponse>('/recovery/complete',
          { action: this.action, capability: this.resetCapability, password });
        this.applyResetStatus(result);
      } catch (error) {
        if (error instanceof RequestFailure && error.payload.error === 'invalid_password') this.state = 'verified';
        throw error;
      }
    });
  }

  async checkReset(): Promise<void> {
    await this.run(async () => this.applyResetStatus(await this.post<AccountActionResponse>('/recovery/status',
      { tenantId: this.tenantId, capability: this.resetCapability })));
  }

  async confirmEmail(): Promise<void> {
    await this.run(async () => {
      await this.post('/email/confirm', { action: this.action, oldAddress: this.actionKind === 2 });
      this.action = undefined;
      this.state = 'complete';
      this.announce('Address confirmed. The change takes effect after both addresses confirm.');
    });
  }

  async changeEmail(): Promise<void> {
    const email = this.email.trim();
    if (!email) return this.fail('Enter the new email address.');
    await this.run(async () => {
      await this.post('/email', { email });
      this.email = '';
      this.announce('Check both email addresses for confirmation links.');
    });
  }

  async prepareTotp(): Promise<void> {
    await this.run(async () => {
      this.pendingFactor = await this.post<{ secret: string; challenge: string }>('/factors/totp', {});
      this.announce('Add the setup key to your authenticator app, then enter its verification code.');
    });
  }

  async confirmTotp(): Promise<void> {
    const challenge = this.pendingFactor?.challenge;
    const code = this.factorCode.trim();
    this.factorCode = '';
    if (!challenge || !code) return this.fail('Enter the verification code from your authenticator app.');
    await this.run(async () => {
      await this.post('/factors/totp/confirm', { challenge, code });
      this.pendingFactor = undefined;
      await this.refreshAccount();
      this.announce('Authenticator app added.');
    });
  }

  async addPasskey(): Promise<void> {
    await this.run(async () => {
      const prepared = await this.post<PasskeyChallenge>('/factors/passkey', {});
      const credential = await requestPasskey(prepared.options, true);
      await this.post('/factors/passkey/confirm', { challenge: prepared.challenge, code: credential });
      await this.refreshAccount();
      this.announce('Passkey added.');
    });
  }

  async createRecoveryCodes(): Promise<void> {
    await this.run(async () => {
      const result = await this.post<{ codes?: string[] }>('/factors/recovery', {});
      this.recoveryCodes = result.codes ?? [];
      this.announce(this.recoveryCodes.length ? 'Save these recovery codes now.' : 'Check your account before trying again.');
    });
  }

  async removeFactor(id: string): Promise<void> {
    await this.run(async () => {
      await this.post(`/factors/${encodeURIComponent(id)}/remove`, {});
      await this.refreshAccount();
      this.announce('Sign-in method removed.');
    });
  }

  async revokeGrant(id: string): Promise<void> {
    await this.run(async () => {
      await this.post(`/grants/${encodeURIComponent(id)}/revoke`, {});
      await this.loadGrants();
      this.announce('Application access revoked.');
    });
  }

  async endSession(id: string, current: boolean): Promise<void> {
    await this.run(async () => {
      await this.post(`/sessions/${encodeURIComponent(id)}/revoke`, {});
      if (current) {
        this.account = undefined;
        this.grants = [];
        this.sessions = [];
        await this.refreshAccount();
      } else {
        await this.loadSessions();
      }
      this.announce('Session ended.');
    });
  }

  async moreGrants(): Promise<void> {
    await this.run(() => this.loadGrants(this.grantCursor));
  }

  async moreSessions(): Promise<void> {
    await this.run(() => this.loadSessions(this.sessionCursor));
  }

  choosePrivacy(operation: 'export' | 'erase'): void {
    this.selectedPrivacy = operation;
    this.showPrivacyConfirmation = true;
    this.privacyAcknowledged = false;
    this.downloadable = false;
    this.privacyPending = false;
    this.recoveryCodes = [];
  }

  async startPrivacy(): Promise<void> {
    if (!this.privacyAcknowledged || !this.selectedPrivacy) return;
    await this.run(async () => {
      const requestId = crypto.randomUUID();
      const result = await this.post<{ requestId: string; receiptCapability?: string }>('/privacy',
        { requestId, operation: this.selectedPrivacy, confirmed: true });
      this.privacyRequest = result.requestId;
      this.privacyCapability = result.receiptCapability ?? '';
      this.showPrivacyConfirmation = false;
      this.privacyPending = true;
      await this.processPrivacy();
    });
  }

  async retryPrivacy(): Promise<void> {
    await this.run(() => this.processPrivacy());
  }

  async downloadReceipt(): Promise<void> {
    await this.run(async () => {
      const response = await submitJson('/api/u2/account/privacy/receipt', this.csrf,
        { tenantId: this.tenantId, capability: this.privacyCapability });
      if (!response.ok) throw new RequestFailure(response.status, {});
      const url = URL.createObjectURL(await response.blob());
      const link = document.createElement('a');
      link.href = url;
      link.download = 'erasure-receipt.json';
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 0);
    });
  }

  get exportUrl(): string {
    return `/api/u2/account/privacy/${encodeURIComponent(this.privacyRequest)}/export`;
  }

  get resetUrl(): string {
    return '/account/action?tenant=' + encodeURIComponent(this.tenantId);
  }

  private async load(): Promise<void> {
    await this.refreshAccount();
    if (this.invite || this.actionPage) {
      await this.loadAction();
      return;
    }
    if (this.account?.signedIn) {
      await Promise.all([this.loadGrants(), this.loadSessions()]);
    }
  }

  private async loadAction(): Promise<void> {
    if (this.invite && this.parameters.has('result')) {
      this.state = this.parameters.get('result') === 'complete' ? 'complete' : 'unavailable';
      return;
    }
    if (!this.action) {
      this.state = this.invite || !this.tenantId ? 'unavailable' : 'start';
      return;
    }
    this.state = 'unavailable';
    if (this.invite) {
      const ready = await this.post<{ providers: ProviderChoice[] }>('/invite', this.action);
      this.providers = ready.providers;
      this.state = 'ready';
    } else if (this.confirmingEmail) {
      this.state = 'ready';
    } else {
      const verified = await this.post<AccountActionResponse>('/recovery/verify', this.action);
      this.resetCapability = verified.capability ?? '';
      this.state = this.resetCapability ? 'verified' : 'unavailable';
    }
  }

  private readActionLink(): void {
    this.tenantId = this.parameters.get('tenant') ?? '';
    if (!this.invite && !this.actionPage || !window.location.hash) return;
    try {
      const message = JSON.parse(decodeURIComponent(window.location.hash.substring(1)));
      const raw = message.Action ?? message.action;
      if (raw && typeof (raw.Proof ?? raw.proof) === 'string') {
        this.action = { tenantId: raw.TenantId ?? raw.tenantId, userId: raw.UserId ?? raw.userId,
          operationId: raw.OperationId ?? raw.operationId, proof: raw.Proof ?? raw.proof };
        this.tenantId = this.action.tenantId;
        this.actionKind = message.Kind ?? message.kind;
      }
    } catch {
      this.state = 'unavailable';
    } finally {
      window.history.replaceState(null, '', window.location.pathname + window.location.search);
    }
  }

  private async refreshAccount(): Promise<void> {
    this.account = await readAccount<AccountView>();
    this.csrf = this.account.csrfToken;
    if (!this.tenantId) this.tenantId = this.account.tenantId ?? '';
  }

  private async loadGrants(cursor?: string): Promise<void> {
    const page = await readAccount<{ grants: AccountGrant[]; nextCursor?: string }>(
      `/grants${cursor ? '?cursor=' + encodeURIComponent(cursor) : ''}`);
    this.grants = cursor ? [...this.grants, ...page.grants] : page.grants;
    this.grantCursor = page.nextCursor;
  }

  private async loadSessions(cursor?: string): Promise<void> {
    const page = await readAccount<{ sessions: AccountSession[]; nextCursor?: string }>(
      `/sessions${cursor ? '?cursor=' + encodeURIComponent(cursor) : ''}`);
    this.sessions = cursor ? [...this.sessions, ...page.sessions] : page.sessions;
    this.sessionCursor = page.nextCursor;
  }

  private async processPrivacy(): Promise<void> {
    const result = this.isErasure
      ? await this.post<AccountActionResponse>('/privacy/erasure', { tenantId: this.tenantId, capability: this.privacyCapability })
      : await this.post<AccountActionResponse>(`/privacy/${encodeURIComponent(this.privacyRequest)}/export`, {});
    this.privacyPending = result.stage !== 'complete';
    this.downloadable = !this.privacyPending;
    if (this.isErasure) {
      this.grants = [];
      this.sessions = [];
      this.pendingFactor = undefined;
      await this.refreshAccount();
    }
    this.announce(this.privacyPending ? 'Your request is still being processed.' : 'Your request is complete.');
  }

  private applyResetStatus(result: AccountActionResponse): void {
    if (result.stage === 'complete') {
      this.state = 'complete';
      this.action = undefined;
      this.resetCapability = '';
      this.announce('Your password was reset. Use your new password the next time you sign in.');
    } else {
      this.state = 'pending';
      this.announce('We’re still checking the reset. You can check again without entering a password.');
    }
  }

  private post<T = unknown>(path: string, body: object): Promise<T> {
    return postAccount<T>(`/api/u2/account${path}`, this.csrf, body);
  }

  private async run(callback: () => Promise<void>): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    this.error = '';
    this.notice = '';
    this.recoveryCodes = [];
    this.detector.markForCheck();
    try {
      await callback();
    } catch (error) {
      this.fail(error instanceof RequestFailure ? error.message : 'We couldn’t complete that request. Try again shortly.');
    } finally {
      this.busy = false;
      this.detector.markForCheck();
    }
  }

  private announce(message: string): void {
    this.notice = message;
    this.detector.detectChanges();
    this.status?.nativeElement.focus();
  }

  private fail(message: string): void {
    this.error = message;
    this.detector.detectChanges();
    this.alert?.nativeElement.focus();
  }
}
