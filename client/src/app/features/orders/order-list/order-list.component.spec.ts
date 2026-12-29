import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { OrderListComponent } from './order-list.component';

describe('OrderListComponent', () => {
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  const select = (): HTMLSelectElement => harness.routeNativeElement!.querySelector('select')!;

  async function expectRequest(state: string | null, page: string): Promise<void> {
    const request = http.expectOne((r) => r.url.endsWith('/api/orders'));
    expect(request.request.params.get('state')).toBe(state);
    expect(request.request.params.get('page')).toBe(page);
    request.flush({ items: [], page: Number(page), pageSize: 20, totalCount: 45 });
    await harness.fixture.whenStable();
  }

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter(
          [{ path: 'orders', component: OrderListComponent }],
          withComponentInputBinding(),
        ),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    harness = await RouterTestingHarness.create();
  });

  it('shows the state from the address', async () => {
    await harness.navigateByUrl('/orders?state=Paid');
    await expectRequest('Paid', '1');

    expect(select().value).toBe('Paid');
  });

  it('shows every order without a state or with an unknown one', async () => {
    await harness.navigateByUrl('/orders');
    await expectRequest(null, '1');
    expect(select().value).toBe('');

    await harness.navigateByUrl('/orders?state=Lost');
    http.expectNone((r) => r.url.endsWith('/api/orders'));
  });

  it('keeps the chosen state in the address and starts at the first page', async () => {
    await harness.navigateByUrl('/orders?state=Paid');
    await expectRequest('Paid', '1');
    harness
      .routeNativeElement!.querySelector<HTMLButtonElement>('app-pagination button:last-of-type')!
      .click();
    await harness.fixture.whenStable();
    await expectRequest('Paid', '2');

    select().value = 'Shipped';
    select().dispatchEvent(new Event('change'));
    await harness.fixture.whenStable();
    await expectRequest('Shipped', '1');
  });

  it('keeps the customer when the state changes, until all customers are shown', async () => {
    const expectCustomer = async (
      customerId: string | null,
      state: string | null,
    ): Promise<void> => {
      const request = http.expectOne((r) => r.url.endsWith('/api/orders'));
      expect(request.request.params.get('customerId')).toBe(customerId);
      expect(request.request.params.get('state')).toBe(state);
      expect(request.request.params.get('page')).toBe('1');
      request.flush({ items: [], page: 1, pageSize: 20, totalCount: 0 });
      await harness.fixture.whenStable();
    };
    const showAll = (): HTMLAnchorElement | undefined =>
      Array.from(harness.routeNativeElement!.querySelectorAll('a')).find((a) =>
        a.textContent?.includes('Show all customers'),
      );

    await harness.navigateByUrl('/orders?customerId=c-1');
    await expectCustomer('c-1', null);

    select().value = 'Paid';
    select().dispatchEvent(new Event('change'));
    await harness.fixture.whenStable();
    await expectCustomer('c-1', 'Paid');

    showAll()!.click();
    await harness.fixture.whenStable();
    await expectCustomer(null, 'Paid');
    expect(showAll()).toBeUndefined();
  });
});
