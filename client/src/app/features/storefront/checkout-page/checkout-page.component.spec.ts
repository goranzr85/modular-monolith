import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { CartService } from '../../../core/cart/cart.service';
import { CheckoutPageComponent } from './checkout-page.component';

const PROFILE = {
  firstName: 'Ana',
  middleName: null,
  lastName: 'Doe',
  email: 'ana@example.test',
  phone: null,
  shippingAddress: { street: '1 First St', city: 'Springfield', state: 'IL', zip: '62704' },
};

describe('CheckoutPageComponent', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<CheckoutPageComponent>;

  const profileRequest = (method: string): TestRequest =>
    http.expectOne((request) => request.method === method && request.url.endsWith('/my/profile'));
  const input = (name: string): HTMLInputElement =>
    fixture.nativeElement.querySelector(`[formControlName=${name}]`);

  function type(name: string, value: string): void {
    input(name).value = value;
    input(name).dispatchEvent(new Event('input'));
  }

  async function submit(): Promise<void> {
    fixture.nativeElement.querySelector('form').dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  }

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            firstName: signal('Nora'),
            lastName: signal('New'),
            email: signal('nora@example.test'),
          },
        },
      ],
    });
    TestBed.inject(CartService).add('A', 5);
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(CheckoutPageComponent);
  });

  it('starts from the name of the account before the first save', async () => {
    profileRequest('GET').flush({}, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();

    expect(input('firstName').value).toBe('Nora');
    expect(input('lastName').value).toBe('New');
    expect(fixture.nativeElement.textContent).toContain('nora@example.test');
  });

  it('does not send a form without an address', async () => {
    profileRequest('GET').flush({}, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    type('street', '   ');

    await submit();

    http.expectNone((request) => request.method === 'PUT');
    expect(fixture.nativeElement.textContent).not.toContain('Your address is saved.');
  });

  it('shows the saved details, saves the changed ones without the email, and keeps the cart', async () => {
    profileRequest('GET').flush(PROFILE);
    await fixture.whenStable();
    expect(input('street').value).toBe('1 First St');
    type('street', ' 2 Second St ');

    await submit();
    const put = profileRequest('PUT');
    put.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    const { email: _, ...details } = PROFILE;
    expect(put.request.body).toEqual({
      ...details,
      shippingAddress: { ...PROFILE.shippingAddress, street: '2 Second St' },
    });
    expect(fixture.nativeElement.textContent).toContain('Your address is saved.');
    expect(TestBed.inject(CartService).count()).toBe(1);
  });

  it('shows no empty form when the details could not be read, so they are not overwritten', async () => {
    profileRequest('GET').flush({}, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(fixture.nativeElement.querySelector('form')).toBeNull();
  });
});
