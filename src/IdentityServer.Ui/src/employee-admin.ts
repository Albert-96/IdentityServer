import { Component, signal } from '@angular/core';
import { submitJson } from './api';

interface MoveStatus {
  displayName: string;
  tenantStatus: string;
  phase: string;
  windowStartsAt: string;
  windowEndsAt: string;
}

@Component({
  selector: 'identity-server',
  templateUrl: './employee-admin.html',
  styleUrl: './employee-admin.css',
})
export class EmployeeAdmin {
  readonly ready = signal(false);
  readonly mayManageEmployees = signal(false);
  readonly busy = signal(false);
  readonly status = signal('Checking your employee session…');
  readonly maintenance = signal<MoveStatus | null>(null);
  private csrf = '';

  constructor() {
    void this.load();
  }

  async provision(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const data = new FormData(form);
    await this.post('/api/u4/employee/tenants', Object.fromEntries(data),
      'The tenant and initial administrator invitation are ready.');
  }

  async move(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const data = new FormData(form);
    const { tenantId, ...input } = Object.fromEntries(data);
    await this.post(`/api/u4/employee/tenants/${encodeURIComponent(String(tenantId))}/moves`, input,
      'Maintenance window recorded.');
  }

  async operate(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const data = new FormData(form);
    const tenant = encodeURIComponent(String(data.get('tenantId')));
    const operation = encodeURIComponent(String(data.get('operationId')));
    const action = data.get('action');
    const path = `/api/u4/employee/tenants/${tenant}/moves/${operation}`;
    if (action === 'status') {
      await this.readMoveStatus(path);
      return;
    }

    await this.post(`${path}/${action === 'abort' ? 'abort' : 'execute'}`, {},
      action === 'abort' ? 'The move was stopped before cutover.' : 'The tenant is available on the destination.');
  }

  private async readMoveStatus(path: string): Promise<void> {
    if (this.busy() || !this.ready()) return;
    this.busy.set(true);
    this.maintenance.set(null);
    try {
      const response = await fetch(path, { credentials: 'same-origin', cache: 'no-store' });
      if (response.ok) {
        this.maintenance.set(await response.json() as MoveStatus);
        this.status.set('Maintenance status loaded.');
      } else {
        this.status.set('The move status is unavailable.');
      }
    } catch {
      this.status.set('The move status could not be read. Try again.');
    } finally {
      this.busy.set(false);
    }
  }

  async suspend(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const data = new FormData(form);
    const tenant = encodeURIComponent(String(data.get('tenantId')));
    const suspended = data.get('action') === 'suspend';
    await this.post(`/api/u4/employee/tenants/${tenant}/suspension`,
      { operationId: data.get('operationId'), suspended },
      suspended ? 'The tenant is suspended.' : 'The tenant is active.', 'PUT');
  }

  async employeeRole(event: SubmitEvent, form: HTMLFormElement): Promise<void> {
    event.preventDefault();
    const data = new FormData(form);
    const employee = encodeURIComponent(String(data.get('employeeId')));
    await this.post(`/api/u4/employee/members/${employee}/platform-administrator`,
      { operationId: data.get('operationId'), enabled: data.get('action') === 'enable' },
      'Employee role saved.', 'PUT');
  }

  private async load(): Promise<void> {
    try {
      const response = await fetch('/api/u4/employee/tenants/session', { cache: 'no-store', credentials: 'same-origin' });
      if (!response.ok) {
        this.status.set('A verified platform administrator session is required.');
        return;
      }

      const { csrfToken, mayManageEmployees } = await response.json() as { csrfToken: string; mayManageEmployees: boolean };
      this.csrf = csrfToken;
      this.mayManageEmployees.set(mayManageEmployees);
      this.ready.set(true);
      this.status.set('Employee administration is ready.');
    } catch {
      this.status.set('Could not check the employee session. Refresh the page to try again.');
    }
  }

  private async post(path: string, body: object, success: string, method: 'POST' | 'PUT' = 'POST'): Promise<void> {
    if (this.busy() || !this.ready()) return;
    this.busy.set(true);
    this.maintenance.set(null);
    this.status.set('Processing the operation…');
    try {
      const response = await submitJson(path, this.csrf, body, method);
      this.status.set(response.ok ? success : 'The operation did not complete. Check the details and current tenant state.');
    } catch {
      this.status.set('The connection was interrupted. Check the current state before retrying with the same operation ID.');
    } finally {
      this.busy.set(false);
    }
  }
}
