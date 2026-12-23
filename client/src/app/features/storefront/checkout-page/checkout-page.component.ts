import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { CartService } from '../../../core/cart/cart.service';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { FormFieldComponent } from '../../../shared/ui/form-field/form-field.component';
import { SkeletonComponent } from '../../../shared/ui/skeleton/skeleton.component';
import { notBlank } from '../../../shared/validators/custom-validators';
import { CartContents } from '../data/cart-contents';
import { ProfileService } from '../data/profile.service';

@Component({
  selector: 'app-storefront-checkout-page',
  imports: [CurrencyPipe, ReactiveFormsModule, RouterLink, BannerComponent, ButtonComponent, FormFieldComponent, SkeletonComponent],
  providers: [CartContents],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a routerLink="/cart" class="text-sm text-text-muted hover:text-text">&larr; Cart</a>
    <h1 class="mt-2 text-xl font-semibold text-text">Checkout</h1>

    @if (cart.count() === 0) {
      <p class="mt-4 text-sm text-text-muted">Your cart is empty.</p>
      <a routerLink="/" class="mt-2 inline-block text-sm font-medium text-accent hover:text-accent-hover">Browse products</a>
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
                <app-form-field #firstName label="First name" [control]="form.controls.firstName" [required]="true">
                  <input formControlName="firstName" [id]="firstName.fieldId" autocomplete="given-name" class="app-input" />
                </app-form-field>
                <app-form-field #middleName label="Middle name" [control]="form.controls.middleName">
                  <input formControlName="middleName" [id]="middleName.fieldId" autocomplete="additional-name" class="app-input" />
                </app-form-field>
                <app-form-field #lastName label="Last name" [control]="form.controls.lastName" [required]="true">
                  <input formControlName="lastName" [id]="lastName.fieldId" autocomplete="family-name" class="app-input" />
                </app-form-field>
              </div>

              <div formGroupName="shippingAddress" class="flex flex-col gap-4">
                <app-form-field #street label="Street" [control]="address.street" [required]="true">
                  <input formControlName="street" [id]="street.fieldId" autocomplete="shipping street-address" class="app-input" />
                </app-form-field>
                <div class="grid grid-cols-1 gap-4 sm:grid-cols-3">
                  <app-form-field #city label="City" [control]="address.city" [required]="true">
                    <input formControlName="city" [id]="city.fieldId" autocomplete="shipping address-level2" class="app-input" />
                  </app-form-field>
                  <app-form-field #state label="State" [control]="address.state" [required]="true">
                    <input formControlName="state" [id]="state.fieldId" autocomplete="shipping address-level1" class="app-input" />
                  </app-form-field>
                  <app-form-field #zip label="ZIP code" [control]="address.zip" [required]="true">
                    <input formControlName="zip" [id]="zip.fieldId" autocomplete="shipping postal-code" class="app-input" />
                  </app-form-field>
                </div>
              </div>

              <app-form-field #phone label="Phone" [control]="form.controls.phone">
                <input formControlName="phone" [id]="phone.fieldId" type="tel" autocomplete="tel" class="app-input" />
              </app-form-field>

              <p class="text-sm text-text-muted">We'll write to {{ auth.email() }}, the address of your account.</p>

              <div><button app-button type="submit" [loading]="saving()">Save address</button></div>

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
          @if (contents.hasChangedPrices()) {
            <div class="mt-3"><app-banner kind="warning" message="Some prices changed since you added these items." /></div>
          }

          @if (contents.rows(); as rows) {
            <ul class="mt-3 flex flex-col gap-2 text-sm text-text" data-testid="summary">
              @for (row of rows; track row.sku) {
                <li class="flex justify-between gap-3">
                  <span>{{ row.quantity }} × {{ row.product?.name ?? row.sku }}</span>
                  @if (row.product; as product) {
                    <span class="tabular-nums">{{ product.price * row.quantity | currency: 'USD' }}</span>
                  } @else {
                    <span class="text-danger">no longer in the shop</span>
                  }
                </li>
              }
            </ul>
            <p class="mt-3 flex justify-between border-t border-border pt-3 text-sm font-medium text-text">
              <span>Total</span><span class="tabular-nums">{{ contents.total() | currency: 'USD' }}</span>
            </p>
          }

          <p class="mt-4 text-sm text-text-muted">Ordering is not open yet. Your cart stays in this browser.</p>
        </section>
      </div>
    }
  `,
})
export class CheckoutPageComponent {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly profiles = inject(ProfileService);
  protected readonly auth = inject(AuthService);
  protected readonly cart = inject(CartService);
  protected readonly contents = inject(CartContents);

  protected readonly loading = signal(true);
  protected readonly loaded = signal(false);
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly errorMessage = signal<string | null>(null);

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
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const { firstName, middleName, lastName, phone, shippingAddress } = this.form.getRawValue();

    this.errorMessage.set(null);
    this.saving.set(true);
    this.profiles
      .save({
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
      })
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: () => this.saved.set(true),
        error: (error) => this.errorMessage.set(extractErrorMessage(error)),
      });
  }
}
