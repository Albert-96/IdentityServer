import { ChangeDetectorRef, Component, ElementRef, InjectionToken, ViewChild, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { Interaction, ProviderChoice, RequestFailure, readInteraction, submitInteraction } from './api';
import { PasskeyChallenge, postAccount, requestPasskey, webAuthnAvailable } from './account-api';
import { AccountExperience } from './account-experience';

export const browserLocation = new InjectionToken<Location>('browser location', { factory: () => window.location });

@Component({
  selector: 'identity-server',
  imports: [ButtonModule, FormsModule, InputTextModule, MessageModule, AccountExperience],
  templateUrl: './sign-in.html',
  styleUrl: './sign-in.css',
})
export class IdentityServer {
  private readonly location = inject(browserLocation);
  private readonly changeDetector = inject(ChangeDetectorRef);
  private readonly flow = new URLSearchParams(this.location.search).get('flow');
  private csrfToken = '';

  @ViewChild('errorSummary') errorSummary?: ElementRef<HTMLElement>;
  @ViewChild('stepHeading') stepHeading?: ElementRef<HTMLElement>;

  readonly admin = this.location.pathname === '/admin/clients';
  readonly account = this.location.pathname === '/account' || this.location.pathname.startsWith('/account/');
  readonly canUsePasskey = webAuthnAvailable();
  stage: NonNullable<Interaction['stage']> = 'discover';
  organization = '';
  tenantId = '';
  providers: ProviderChoice[] = [];
  factorMethod: 'totp' | 'recovery' = 'totp';
  factorCode = '';
  organizationCode = '';
  email = '';
  password = '';
  pending = true;
  available = false;
  error = '';
  fields: Record<string, string> = {};
  consentClient = '';
  consentScopes: string[] = [];
  clientId = '';
  displayName = '';
  redirectUri = '';
  postLogoutUri = '';
  requestedScopes = 'openid';
  issuedSecret = '';
  auditRecoveryId = '';

  get heading(): string {
    if (this.admin) {
      return this.organization ? 'Register a client' : 'Administrator sign-in';
    }
    if (this.stage === 'consent') {
      return 'Review access';
    }
    if (this.stage === 'secondFactor') {
      return 'Verify your sign-in';
    }
    return this.organization ? `Sign in to ${this.organization}` : 'Sign in';
  }

  ngOnInit(): void {
    if (!this.account) void this.load();
  }

  async discover(byCode: boolean): Promise<void> {
    const email = this.email.trim();
    const organizationCode = this.organizationCode.trim();
    if (byCode ? !organizationCode : !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) {
      this.showError(byCode ? 'Enter an organization code.' : 'Enter a valid email address.',
        byCode ? { organizationCode: 'Enter your organization code.' } : { email: 'Enter a valid email address.' });
      return;
    }
    await this.run(async () => {
      const interaction = await submitInteraction(this.flowPath('discover'), this.csrfToken,
        { email, organizationCode, useOrganizationCode: byCode });
      this.apply(interaction);
      if (byCode && this.stage === 'organization') {
        this.showError('Check the organization code and try again.', { organizationCode: 'This code did not identify an organization.' });
      }
    });
  }

  switchOrganization(): void {
    this.stage = 'organization';
    this.password = '';
    this.factorCode = '';
    this.providers = [];
    this.organization = '';
    this.fields = {};
    this.error = '';
  }

  async submitCredentials(): Promise<void> {
    if (!this.email.trim() || !this.password || (this.admin && !this.organizationCode.trim())) {
      const fields: Record<string, string> = {};
      if (!this.email.trim()) fields['email'] = 'Enter your email address.';
      if (!this.password) fields['password'] = 'Enter your password.';
      if (this.admin && !this.organizationCode.trim()) fields['organizationCode'] = 'Enter your organization code.';
      this.showError('Complete the highlighted fields.', fields);
      return;
    }

    const password = this.password;
    this.password = '';
    await this.run(async () => {
      const path = this.admin ? '/api/u1/admin/session' : this.flowPath('credentials');
      const interaction = await submitInteraction(path, this.csrfToken,
        { email: this.email.trim(), password, organization: this.organizationCode.trim() });
      await this.applySignedIn(interaction);
    });
  }

  async submitFactor(): Promise<void> {
    const code = this.factorCode.trim();
    this.factorCode = '';
    if (!code) {
      this.showError('Enter your verification code.');
      return;
    }
    await this.run(async () => this.applySignedIn(await submitInteraction(this.accountFlow('factor'), this.csrfToken,
      { method: this.factorMethod, code })));
  }

  async signInWithPasskey(): Promise<void> {
    await this.run(async () => {
      const prepared = await postAccount<PasskeyChallenge>(this.accountFlow('passkey'), this.csrfToken, {});
      const credential = await requestPasskey(prepared.options, false);
      await this.applySignedIn(await submitInteraction(this.accountFlow('passkey/confirm'), this.csrfToken,
        { challenge: prepared.challenge, credential }));
    });
  }

  async signInWithProvider(providerId: string): Promise<void> {
    await this.run(async () => {
      const { next } = await postAccount<{ next: string }>(
        `/api/u2/federation/signin/${encodeURIComponent(this.flow ?? '')}`, this.csrfToken, { providerId });
      this.location.assign(next);
    });
  }

  async consent(approved: boolean): Promise<void> {
    await this.run(async () => this.apply(
      await submitInteraction(this.flowPath('consent'), this.csrfToken, { approved })));
  }

  async register(): Promise<void> {
    this.issuedSecret = '';
    this.auditRecoveryId = '';
    await this.run(async () => {
      const registration = await submitInteraction('/api/u1/admin/clients', this.csrfToken, {
        clientId: this.clientId.trim(),
        displayName: this.displayName.trim(),
        redirectUris: [this.redirectUri.trim()],
        postLogoutRedirectUris: this.postLogoutUri.trim() ? [this.postLogoutUri.trim()] : [],
        grant: 'authorization_code',
        scopes: this.requestedScopes.trim().split(/\s+/).filter(Boolean),
      });
      this.issuedSecret = registration.clientSecret ?? '';
      this.auditRecoveryId = registration.auditRecoveryId ?? '';
    });
  }

  private async load(): Promise<void> {
    this.pending = false;
    if (!this.admin && (!this.flow || !/^[a-f0-9-]{32,36}$/i.test(this.flow))) {
      this.showError('Start sign-in from your application to continue.');
      return;
    }

    await this.run(async () => {
      const interaction = await readInteraction(this.admin ? '/api/u1/admin/session' : this.flowPath());
      this.apply(interaction);
      this.available = true;
    });
  }

  private async run(action: () => Promise<void>): Promise<void> {
    if (this.pending) return;
    this.pending = true;
    this.fields = {};
    this.error = '';
    this.changeDetector.markForCheck();
    try {
      await action();
    } catch (error) {
      if (error instanceof RequestFailure && error.status === 401) {
        this.showError('We couldn’t sign you in with those details.');
      } else if (error instanceof RequestFailure && error.status === 429) {
        this.showError('Too many attempts. Wait a minute and try again.');
      } else if (error instanceof RequestFailure) {
        this.showError(error.payload.message ?? 'Check the highlighted fields and try again.', error.payload.fields);
      } else {
        this.showError('We couldn’t complete that request. Try again shortly.');
      }
    } finally {
      this.pending = false;
      this.changeDetector.markForCheck();
    }
  }

  private apply(interaction: Interaction): void {
    if (typeof interaction.csrfToken === 'string') this.csrfToken = interaction.csrfToken;
    if (interaction.organization !== undefined) this.organization = interaction.organization;
    if (interaction.tenantId !== undefined) this.tenantId = interaction.tenantId;
    if (interaction.providers !== undefined) this.providers = interaction.providers;
    const previousStage = this.stage;
    if (interaction.stage !== undefined) this.stage = interaction.stage;
    if (interaction.client !== undefined) this.consentClient = interaction.client;
    if (interaction.scopes !== undefined) this.consentScopes = interaction.scopes;
    if (interaction.stage === 'redirect' && interaction.next) this.location.assign(interaction.next);
    if (previousStage !== this.stage && (this.stage === 'secondFactor' || this.stage === 'consent')) {
      this.changeDetector.detectChanges();
      this.stepHeading?.nativeElement.focus();
    }
  }

  private async applySignedIn(interaction: Interaction): Promise<void> {
    if (this.admin || interaction.stage === 'consent') {
      const token = await readInteraction(this.admin ? '/api/u1/admin/session' : this.flowPath());
      this.csrfToken = token.csrfToken ?? '';
    }
    this.apply(interaction);
  }

  private showError(message: string, fields: Record<string, string> = {}): void {
    this.error = message;
    this.fields = fields;
    this.changeDetector.detectChanges();
    this.errorSummary?.nativeElement.focus();
  }

  private flowPath(action?: string): string {
    return `/api/u1/signin/${encodeURIComponent(this.flow ?? '')}${action ? '/' + action : ''}`;
  }

  private accountFlow(action: string): string {
    return `/api/u2/signin/${encodeURIComponent(this.flow ?? '')}/${action}`;
  }
}
