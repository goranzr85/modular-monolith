import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { PERMISSIONS } from '../../../core/auth/permissions';
import { CustomerDetailComponent } from './customer-detail.component';

describe('CustomerDetailComponent', () => {
  async function ordersLink(permissions: string[]): Promise<string | null | undefined> {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: AuthService,
          useValue: { hasPermission: (permission: string) => permissions.includes(permission) },
        },
      ],
    });
    const fixture = TestBed.createComponent(CustomerDetailComponent);
    fixture.componentRef.setInput('id', 'c-1');
    await fixture.whenStable();
    TestBed.inject(HttpTestingController)
      .expectOne((r) => r.url.endsWith('/customers/c-1'))
      .flush({
        id: 'c-1',
        firstName: 'Ana',
        middleName: null,
        lastName: 'Anic',
        email: 'ana@example.com',
        phone: null,
        shippingAddress: { street: 'Main 1', city: 'Town', state: 'TS', zip: '11000' },
      });
    await fixture.whenStable();
    const element: HTMLElement = fixture.nativeElement;
    expect(element.querySelector('h1')!.textContent).toContain('Ana');

    return Array.from(element.querySelectorAll('a'))
      .find((a) => a.textContent?.includes('View orders'))
      ?.getAttribute('href');
  }

  it('links to the orders of the customer', async () => {
    expect(await ordersLink([PERMISSIONS.order.view])).toBe('/console/orders?customerId=c-1');
  });

  it('has no link without the permission to view orders', async () => {
    expect(await ordersLink([])).toBeUndefined();
  });
});
