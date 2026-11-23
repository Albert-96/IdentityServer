import { bootstrapApplication } from '@angular/platform-browser';
import Aura from '@primeuix/themes/aura';
import { providePrimeNG } from 'primeng/config';
import { IdentityServer } from './sign-in';

void bootstrapApplication(IdentityServer, {
  providers: [providePrimeNG({ theme: { preset: Aura, options: { darkModeSelector: false } } })],
});
