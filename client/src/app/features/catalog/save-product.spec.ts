import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { NotificationService } from '../../core/services/notification.service';
import { CreateProductComponent } from './create-product/create-product.component';
import { EditProductComponent } from './edit-product/edit-product.component';

describe('Saving a product', () => {
  const product = { sku: 'LAMP-1', name: 'Lamp', description: 'A lamp', price: 5 };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  async function startCreating() {
    const fixture = TestBed.createComponent(CreateProductComponent);
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;

    page.querySelectorAll<HTMLInputElement>('[formControlName]').forEach((input) => {
      const name = input.getAttribute('formControlName') as keyof typeof product;
      input.value = String(product[name]);
      input.dispatchEvent(new Event('input'));
    });

    return submit(fixture, 'POST');
  }

  async function startEditing() {
    const fixture = TestBed.createComponent(EditProductComponent);
    fixture.componentRef.setInput('sku', product.sku);
    await fixture.whenStable();
    http()
      .expectOne((request) => request.method === 'GET')
      .flush({ ...product, imageUrl: null, version: 1 });
    await fixture.whenStable();

    return submit(fixture, 'PUT');
  }

  async function submit(
    fixture: { nativeElement: HTMLElement; destroy(): void; whenStable(): Promise<unknown> },
    method: string,
  ) {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const file = fixture.nativeElement.querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(file, 'files', { value: [new File(['x'], 'lamp.png')] });
    file.dispatchEvent(new Event('change'));
    fixture.nativeElement.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
    const request = http().expectOne((r) => r.method === method);

    return { fixture, navigate, request };
  }

  const http = () => TestBed.inject(HttpTestingController);
  const image = (): TestRequest => http().expectOne((request) => request.url.endsWith('/image'));
  const toasts = () =>
    TestBed.inject(NotificationService)
      .notifications()
      .map(({ kind, message }) => ({ kind, message }));

  describe.each([
    { action: 'create', start: startCreating, done: 'Product LAMP-1 created.' },
    { action: 'edit', start: startEditing, done: 'Product LAMP-1 updated.' },
  ])('$action', ({ start, done }) => {
    it('returns to the catalog', async () => {
      const { navigate, request } = await start();

      request.flush(null);
      image().flush(null);

      expect(navigate).toHaveBeenCalledExactlyOnceWith('/console/catalog');
      expect(toasts()).toEqual([{ kind: 'success', message: done }]);
    });

    it('finishes without moving someone who already left', async () => {
      const { fixture, navigate, request } = await start();

      fixture.destroy();
      request.flush(null);
      image().flush(null);

      expect(navigate).not.toHaveBeenCalled();
      expect(toasts()).toEqual([{ kind: 'success', message: done }]);
    });

    it('tells someone who already left that saving failed', async () => {
      const { fixture, request } = await start();

      fixture.destroy();
      request.flush({ detail: 'Refused.' }, { status: 409, statusText: 'Conflict' });

      expect(toasts()).toEqual([
        { kind: 'error', message: expect.stringMatching(/LAMP-1.*Refused\./) },
      ]);
    });

    it('shows a failure on the page to someone who stayed', async () => {
      const { fixture, request } = await start();

      request.flush({ detail: 'Refused.' }, { status: 409, statusText: 'Conflict' });
      await fixture.whenStable();

      expect(fixture.nativeElement.querySelector('app-banner')!.textContent).toContain('Refused.');
      expect(toasts()).toEqual([]);
    });
  });
});
