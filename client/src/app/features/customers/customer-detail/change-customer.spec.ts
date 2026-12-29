import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { CustomerDetailComponent } from './customer-detail.component';

describe('CustomerDetailComponent, when the customer changes', () => {
  async function open(id: string) {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: { hasPermission: () => false } },
      ],
    });
    const fixture = TestBed.createComponent(CustomerDetailComponent);
    const show = async (next: string) => {
      fixture.componentRef.setInput('id', next);
      await fixture.whenStable();
    };
    await show(id);

    return { fixture, show, page: fixture.nativeElement as HTMLElement };
  }

  const request = (id: string) =>
    TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith(`/customers/${id}`));

  const customer = (id: string, firstName: string) => ({
    id,
    firstName,
    middleName: null,
    lastName: 'Anic',
    email: 'a@example.com',
    phone: null,
    shippingAddress: { street: 'Main 1', city: 'Town', state: 'TS', zip: '11000' },
  });

  it('forgets the error of the previous one', async () => {
    const { fixture, show, page } = await open('c-1');
    request('c-1').flush({ detail: 'Unknown.' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    expect(page.textContent).toContain('Unknown.');

    await show('c-2');
    request('c-2').flush(customer('c-2', 'Mia'));
    await fixture.whenStable();

    expect(page.textContent).not.toContain('Unknown.');
    expect(page.querySelector('h1')!.textContent).toContain('Mia');
  });

  it('cancels the request for the previous one', async () => {
    const { show } = await open('c-1');
    const first = request('c-1');

    await show('c-2');

    expect(first.cancelled).toBe(true);
    expect(request('c-2').cancelled).toBe(false);
  });
});
