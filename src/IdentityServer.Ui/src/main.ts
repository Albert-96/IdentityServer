import { bootstrapApplication } from '@angular/platform-browser';
import Aura from '@primeuix/themes/aura';
import { providePrimeNG } from 'primeng/config';
import { EmployeeAdmin } from './employee-admin';
import { TenantAdmin } from './tenant-admin';
import { IdentityServer } from './sign-in';

if (window.location.pathname === '/employee/tenants') {
  void bootstrapApplication(EmployeeAdmin);
} else if (window.location.pathname === '/admin/tenant') {
  void bootstrapApplication(TenantAdmin);
} else {
  void bootstrapApplication(IdentityServer, {
    providers: [providePrimeNG({ theme: { preset: Aura, options: { darkModeSelector: false } } })],
  });
}
