import { CurrencyPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { finalize, switchMap } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { CartService } from '../../../core/cart/cart.service';
import { PendingOrderService } from '../../../core/cart/pending-order.service';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { FormFieldComponent } from '../../../shared/ui/form-field/form-field.component';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import { notBlank } from '../../../shared/validators/custom-validators';
import { CartContents } from '../data/cart-contents';
import { MyOrdersService, PlaceOrderProblem } from '../data/my-orders.service';
import { ProfileService, SaveProfileRequest } from '../data/profile.service';

@Component({
  selector: 'app-storefront-checkout-page',
  imports: [
    CurrencyPipe,
    ReactiveFormsModule,
    RouterLink,
    BannerComponent,
    ButtonComponent,
    FormFieldComponent,
    SkeletonComponent,
  ],
  providers: [CartContents],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a routerLink="/cart" class="text-sm text-text-muted hover:text-text">&larr; Cart</a>
    <h1 class="mt-2 text-xl font-semibold text-text">Checkout</h1>

    @if (cart.count() === 0) {
      <p class="mt-4 text-sm text-text-muted">Your cart is empty.</p>
      <a
        routerLink="/"
        class="mt-2 inline-block text-sm font-medium text-accent hover:text-accent-hover"
        >Browse products</a
      >
    } @else {
      <div class="mt-4 grid gap-8 md:grid-cols-[3fr_2fr]">
        <section>
          <h2 class="font-medium text-text">Where should we send it?</h2>

          @if (errorMessage(); as msg) {
            <div class="mt-3"><app-banner kind="error" [message]="msg" /></div>
          }

          @if (loading()) {
            <div class="mt-3"><app-skeleton height="16rem" /></div>
          } @else if (loaded()) {
            <form [formGroup]="form" (ngSubmit)="save()" class="mt-3 flex flex-col gap-4">
              <div class="grid grid-cols-1 gap-4 sm:grid-cols-3">
                <app-form-field
                  #firstName
                  label="First name"
                  [control]="form.controls.firstName"
                  [required]="true"
                >
                  <input
                    formControlName="firstName"
                    [id]="firstName.fieldId"
                    autocomplete="given-name"
                    class="app-input"
                  />
                </app-form-field>
                <app-form-field
                  #middleName
                  label="Middle name"
                  [control]="form.controls.middleName"
                >
                  <input
                    formControlName="middleName"
                    [id]="middleName.fieldId"
                    autocomplete="additional-name"
                    class="app-input"
                  />
                </app-form-field>
                <app-form-field
                  #lastName
                  label="Last name"
                  [control]="form.controls.lastName"
                  [required]="true"
                >
                  <input
                    formControlName="lastName"
                    [id]="lastName.fieldId"
                    autocomplete="family-name"
                    class="app-input"
                  />
                </app-form-field>
              </div>

              <div formGroupName="shippingAddress" class="flex flex-col gap-4">
                <app-form-field #street label="Street" [control]="address.street" [required]="true">
                  <input
                    formControlName="street"
                    [id]="street.fieldId"
                    autocomplete="shipping street-address"
                    class="app-input"
                  />
                </app-form-field>
                <div class="grid grid-cols-1 gap-4 sm:grid-cols-3">
                  <app-form-field #city label="City" [control]="address.city" [required]="true">
                    <input
                      formControlName="city"
                      [id]="city.fieldId"
                      autocomplete="shipping address-level2"
                      class="app-input"
                    />
                  </app-form-field>
                  <app-form-field #state label="State" [control]="address.state" [required]="true">
                    <input
                      formControlName="state"
                      [id]="state.fieldId"
                      autocomplete="shipping address-level1"
                      class="app-input"
                    />
                  </app-form-field>
                  <app-form-field #zip label="ZIP code" [control]="address.zip" [required]="true">
                    <input
                      formControlName="zip"
                      [id]="zip.fieldId"
                      autocomplete="shipping postal-code"
                      class="app-input"
                    />
                  </app-form-field>
                </div>
              </div>

              <app-form-field #phone label="Phone" [control]="form.controls.phone">
                <input
                  formControlName="phone"
                  [id]="phone.fieldId"
                  type="tel"
                  autocomplete="tel"
                  class="app-input"
                />
              </app-form-field>

              <p class="text-sm text-text-muted">
                We'll write to {{ auth.email() }}, the address of your account.
              </p>

              <div>
                <button
                  app-button
                  type="submit"
                  variant="secondary"
                  [loading]="saving()"
                  [disabled]="placing()"
                >
                  Save address
                </button>
              </div>

              @if (saved()) {
                <app-banner kind="success" message="Your address is saved." />
              }
            </form>
          }
        </section>

        <section class="app-card h-fit p-5">
          <h2 class="font-medium text-text">Your order</h2>

          @if (contents.errorMessage(); as msg) {
            <div class="mt-3"><app-banner kind="error" [message]="msg" /></div>
          }
          @if (contents.hasChangedPrices() && !placeMessage()) {
            <div class="mt-3">
              <app-banner
                kind="warning"
                message="Some prices changed since you added these items."
              />
            </div>
          }

          @if (contents.rows(); as rows) {
            <ul class="mt-3 flex flex-col gap-2 text-sm text-text" data-testid="summary">
              @for (row of rows; track row.sku) {
                <li class="flex justify-between gap-3">
                  <span>{{ row.quantity }} × {{ row.product?.name ?? row.sku }}</span>
                  @if (row.product && !unknownSkus().has(row.sku)) {
                    <span class="text-right tabular-nums">
                      {{ row.product.price * row.quantity | currency: 'USD' }}
                      @if (row.oldPrice !== null) {
                        <span class="block text-xs text-warning">
                          {{ row.product.price | currency: 'USD' }} each, was
                          {{ row.oldPrice | currency: 'USD' }}
                        </span>
                      }
                    </span>
                  } @else {
                    <span class="text-right">
                      <span class="text-danger">{{
                        row.product ? 'cannot be ordered' : 'no longer in the shop'
                      }}</span>
                      <button
                        type="button"
                        class="ml-2 text-text-muted hover:text-text"
                        [attr.aria-label]="'Remove ' + (row.product?.name ?? row.sku)"
                        [disabled]="placing()"
                        (click)="cart.remove(row.sku)"
                      >
                        Remove
                      </button>
                    </span>
                  }
                </li>
              }
            </ul>
            <p
              class="mt-3 flex justify-between border-t border-border pt-3 text-sm font-medium text-text"
            >
              <span>Total</span
              ><span class="tabular-nums">{{ contents.total() | currency: 'USD' }}</span>
            </p>
          }

          @if (placeMessage(); as msg) {
            <div class="mt-3"><app-banner kind="warning" [message]="msg" /></div>
          }
          <div class="mt-4">
            <button
              app-button
              type="button"
              [loading]="placing()"
              [disabled]="!canPlace()"
              (click)="place()"
            >
              Place order
            </button>
          </div>
        </section>
      </div>
    }
  `,
})
export class CheckoutPageComponent {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly profiles = inject(ProfileService);
  private readonly orders = inject(MyOrdersService);
  private readonly pendingOrder = inject(PendingOrderService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly auth = inject(AuthService);
  protected readonly cart = inject(CartService);
  protected readonly contents = inject(CartContents);

  protected readonly loading = signal(true);
  protected readonly loaded = signal(false);
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly placing = signal(false);
  protected readonly placeMessage = signal<string | null>(null);
  protected readonly unknownSkus = signal<ReadonlySet<string>>(new Set());
  protected readonly canPlace = computed(
    () =>
      this.loaded() &&
      !this.saving() &&
      this.contents.rows() !== null &&
      !this.contents.hasMissingProducts(),
  );

  protected readonly form = this.fb.group({
    firstName: ['', [notBlank, Validators.maxLength(50)]],
    middleName: ['', [Validators.maxLength(50)]],
    lastName: ['', [notBlank, Validators.maxLength(50)]],
    phone: ['', [Validators.maxLength(50)]],
    shippingAddress: this.fb.group({
      street: ['', [notBlank, Validators.maxLength(100)]],
      city: ['', [notBlank, Validators.maxLength(50)]],
      state: ['', [notBlank, Validators.maxLength(50)]],
      zip: ['', [notBlank, Validators.maxLength(10)]],
    }),
  });
  protected readonly address = this.form.controls.shippingAddress.controls;

  constructor() {
    this.orders
      .settlePending()
      .pipe(takeUntilDestroyed())
      .subscribe((order) => {
        if (order?.state === 'Placed') {
          void this.router.navigate(['/orders', order.id], { replaceUrl: true });
        }
      });

    this.profiles
      .get()
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (profile) => {
          this.form.patchValue(
            profile
              ? { ...profile, middleName: profile.middleName ?? '', phone: profile.phone ?? '' }
              : { firstName: this.auth.firstName(), lastName: this.auth.lastName() },
          );
          this.form.valueChanges.subscribe(() => this.saved.set(false));
          this.loaded.set(true);
        },
        error: (error) => this.errorMessage.set(extractErrorMessage(error)),
      });
  }

  protected save(): void {
    const details = this.readDetails();

    if (!details) {
      return;
    }

    this.errorMessage.set(null);
    this.saving.set(true);
    this.profiles
      .save(details)
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: () => this.saved.set(true),
        error: (error) => this.errorMessage.set(extractErrorMessage(error)),
      });
  }

  protected place(): void {
    const details = this.readDetails();
    const rows = this.contents.rows();

    if (!details || !rows) {
      this.placeMessage.set('Check your name and address first.');
      return;
    }

    const items = rows.flatMap((row) =>
      row.product ? [{ sku: row.sku, quantity: row.quantity, price: row.product.price }] : [],
    );
    const recipient = [details.firstName, details.middleName, details.lastName]
      .filter(Boolean)
      .join(' ');

    this.placeMessage.set(null);
    this.unknownSkus.set(new Set());
    this.placing.set(true);
    this.profiles
      .save(details)
      .pipe(
        switchMap(() =>
          this.orders.place({
            orderId: this.pendingOrder.idToPlace(),
            items,
            recipient,
            shippingAddress: details.shippingAddress,
          }),
        ),
        finalize(() => this.placing.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (order) => void this.router.navigate(['/orders', order.id]),
        error: (error) => this.showWhyNotPlaced(error),
      });
  }

  private showWhyNotPlaced(error: unknown): void {
    this.placeMessage.set(extractErrorMessage(error));

    if (!(error instanceof HttpErrorResponse) || error.status !== 409) {
      return;
    }

    const { prices, unknownSkus } = error.error as PlaceOrderProblem;

    if (prices) {
      this.contents.useOrderPrices(prices);
    } else if (unknownSkus) {
      this.unknownSkus.set(new Set(unknownSkus));
    } else {
      this.pendingOrder.clear();
      this.placeMessage.set('The order was not placed. Please try again.');
    }
  }

  private readDetails(): SaveProfileRequest | null {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return null;
    }

    const { firstName, middleName, lastName, phone, shippingAddress } = this.form.getRawValue();

    return {
      firstName: firstName.trim(),
      middleName: middleName.trim() || null,
      lastName: lastName.trim(),
      phone: phone.trim() || null,
      shippingAddress: {
        street: shippingAddress.street.trim(),
        city: shippingAddress.city.trim(),
        state: shippingAddress.state.trim(),
        zip: shippingAddress.zip.trim(),
      },
    };
  }
}
