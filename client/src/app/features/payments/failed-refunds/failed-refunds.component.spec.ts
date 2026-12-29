import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { FailedRefundsComponent } from './failed-refunds.component';

describe('FailedRefundsComponent', () => {
  it('lists the orders whose refund failed', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    const fixture = TestBed.createComponent(FailedRefundsComponent);
    fixture.detectChanges();

    TestBed.inject(HttpTestingController)
      .expectOne(
        (request) =>
          request.url.endsWith('/api/payments') && request.params.get('refundStatus') === 'Failed',
      )
      .flush({
        items: [
          {
            id: 'p-1',
            orderId: '12345678-aaaa',
            amount: 20,
            status: 'Paid',
            paidAt: '2026-12-24T10:00:00Z',
            refundStatus: 'Failed',
            refundFailedAt: '2026-12-24T11:00:00Z',
          },
        ],
        page: 1,
        pageSize: 20,
        totalCount: 1,
      });
    await fixture.whenStable();

    const link: HTMLAnchorElement = fixture.nativeElement.querySelector(
      'a[href="/console/orders/12345678-aaaa"]',
    );
    expect(link.textContent).toBe('12345678');
    expect(fixture.nativeElement.textContent).toContain('$20.00');
  });
});
