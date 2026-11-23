import { ComponentFixture, TestBed } from '@angular/core/testing';
import { providePrimeNG } from 'primeng/config';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { browserLocation, IdentityServer } from './sign-in';

const flow = '11111111111111111111111111111111';

describe('U1 browser sign-in', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('renders the email input with a visible associated label', async () => {
    const fixture = await start('discover');
    const email = fixture.nativeElement.querySelector('input[data-testid="discovery-email"]');
    const label = fixture.nativeElement.querySelector(`label[for="${email.id}"]`);
    expect(label.textContent.trim()).toBe('Email');
  });

  it('offers organization-code entry without revealing account existence', async () => {
    const fixture = await start('discover');
    button(fixture, 'discovery-use-code').click();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[data-testid="organization-code"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).toContain('administrator can give you this code');
  });

  it('announces pending sign-in and disables duplicate submission', async () => {
    const fixture = await start('credentials');
    const component = fixture.componentInstance;
    component.email = 'contact@example.test';
    component.password = 'temporary-value';
    let finish!: (value: Response) => void;
    vi.stubGlobal('fetch', vi.fn().mockReturnValue(new Promise<Response>(resolve => { finish = resolve; })));
    const pending = component.submitCredentials();
    fixture.detectChanges();

    expect(button(fixture, 'credential-submit').disabled).toBe(true);
    expect(fixture.nativeElement.querySelector('[role="status"]').textContent).toContain('Please wait');
    finish(json({ message: 'denied' }, 401));
    await pending;
  });

  it('focuses validation feedback and describes the invalid field', async () => {
    const fixture = await start('credentials');
    await fixture.componentInstance.submitCredentials();
    const summary = fixture.nativeElement.querySelector('[data-testid="form-error-summary"]');
    const email = fixture.nativeElement.querySelector('[data-testid="credential-email"]');
    expect(document.activeElement).toBe(summary);
    expect(email.getAttribute('aria-describedby')).toBe('credential-email-error');
    expect(email.getAttribute('aria-invalid')).toBe('true');
  });

  it('uses a neutral denial, retains email, and clears the password', async () => {
    const fixture = await start('credentials');
    const component = fixture.componentInstance;
    component.email = 'contact@example.test';
    component.password = 'temporary-value';
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json({ message: 'provider-specific text' }, 401)));
    await component.submitCredentials();
    fixture.detectChanges();

    expect(component.email).toBe('contact@example.test');
    expect(component.password).toBe('');
    expect(fixture.nativeElement.textContent).toContain('We couldn’t sign you in with those details.');
    expect(fixture.nativeElement.textContent).not.toContain('provider-specific text');
  });
});

async function start(stage: 'credentials' | 'discover'): Promise<ComponentFixture<IdentityServer>> {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json({
    csrfToken: 'fixture-csrf', stage, organization: stage === 'credentials' ? 'Example organization' : undefined,
  })));
  await TestBed.configureTestingModule({
    imports: [IdentityServer],
    providers: [
      providePrimeNG(),
      { provide: browserLocation, useValue: { pathname: '/signin', search: `?flow=${flow}`, assign: vi.fn() } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(IdentityServer);
  fixture.detectChanges();
  await vi.waitFor(() => expect(fixture.componentInstance.available).toBe(true));
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture;
}

function button(fixture: ComponentFixture<IdentityServer>, id: string): HTMLButtonElement {
  return fixture.nativeElement.querySelector(`[data-testid="${id}"] button`);
}

function json(body: object, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
}
