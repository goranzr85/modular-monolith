import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  input,
  signal,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { finalize, of, switchMap } from 'rxjs';
import { CatalogService } from '../data/catalog.service';
import { FormFieldComponent } from '../../../shared/ui/form-field/form-field.component';
import { ButtonComponent } from '../../../shared/ui/button/button.component';
import { BannerComponent } from '../../../shared/ui/banner/banner.component';
import { extractErrorMessage } from '../../../core/models/problem-details';
import { NotificationService } from '../../../core/services/notification.service';
import { pricePositive } from '../../../shared/validators/custom-validators';

@Component({
  selector: 'app-edit-product',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, FormFieldComponent, ButtonComponent, BannerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="mx-auto max-w-xl">
      <a routerLink="/console/catalog" class="text-sm text-text-muted hover:text-text"
        >&larr; Catalog</a
      >
      <h1 class="mt-2 text-lg font-semibold text-text">Edit product</h1>
      <p class="mt-1 font-mono text-sm text-text-muted">{{ sku() }}</p>

      @if (errorMessage(); as msg) {
        <div class="mt-4">
          <app-banner
            kind="error"
            [message]="msg"
            [dismissible]="true"
            (dismissed)="errorMessage.set(null)"
          />
          @if (conflict()) {
            <button app-button type="button" variant="secondary" class="mt-2" (click)="load()">
              Load again
            </button>
          }
        </div>
      }

      <form [formGroup]="form" (ngSubmit)="submit()" class="app-card mt-4 flex flex-col gap-4 p-5">
        <app-form-field #nameField label="Name" [control]="form.controls.name" [required]="true">
          <input formControlName="name" [id]="nameField.fieldId" maxlength="50" class="app-input" />
        </app-form-field>

        <app-form-field
          #descField
          label="Description"
          [control]="form.controls.description"
          [required]="true"
        >
          <textarea
            formControlName="description"
            [id]="descField.fieldId"
            rows="3"
            class="app-input"
          ></textarea>
        </app-form-field>

        <app-form-field #priceField label="Price" [control]="form.controls.price" [required]="true">
          <input
            formControlName="price"
            [id]="priceField.fieldId"
            type="number"
            step="0.01"
            min="0.01"
            class="app-input"
          />
        </app-form-field>

        @if (imageSource(); as source) {
          <img [src]="source" alt="Current image" class="size-32 rounded-md object-cover" />
        }

        <div>
          <label class="app-label" for="image">Image (JPEG, PNG or WebP, at most 1 MB)</label>
          <input
            id="image"
            type="file"
            accept="image/jpeg,image/png,image/webp"
            class="app-input"
            (change)="choose($event)"
          />
        </div>

        <div class="mt-2 flex justify-end gap-3">
          <button app-button type="button" variant="secondary" routerLink="/console/catalog">
            Cancel
          </button>
          <button
            app-button
            type="submit"
            variant="primary"
            [loading]="saving()"
            [disabled]="form.invalid || version() === null"
          >
            Save changes
          </button>
        </div>
      </form>
    </div>
  `,
})
export class EditProductComponent implements OnInit {
  readonly sku = input.required<string>();

  private readonly fb = inject(FormBuilder);
  private readonly catalog = inject(CatalogService);
  private readonly router = inject(Router);
  private readonly notifications = inject(NotificationService);
  private readonly destroyRef = inject(DestroyRef);
  private image: File | null = null;

  protected readonly saving = signal(false);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly conflict = signal(false);
  protected readonly version = signal<number | null>(null);
  protected readonly imageSource = signal<string | null>(null);

  protected readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(50)]],
    description: ['', [Validators.required]],
    price: [0, [Validators.required, pricePositive()]],
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.errorMessage.set(null);
    this.conflict.set(false);

    this.catalog.get(this.sku()).subscribe({
      next: (product) => {
        this.form.setValue({
          name: product.name,
          description: product.description,
          price: product.price,
        });
        this.version.set(product.version);
        this.imageSource.set(product.imageUrl ? this.catalog.imageSource(product.imageUrl) : null);
      },
      error: (error) => this.errorMessage.set(extractErrorMessage(error)),
    });
  }

  protected choose(event: Event): void {
    this.image = (event.target as HTMLInputElement).files?.[0] ?? null;
  }

  protected submit(): void {
    const version = this.version();

    if (this.form.invalid || version === null) {
      this.form.markAllAsTouched();
      return;
    }

    this.errorMessage.set(null);
    this.conflict.set(false);
    this.saving.set(true);

    const sku = this.sku();

    this.catalog
      .updateProduct(sku, { ...this.form.getRawValue(), version })
      .pipe(
        switchMap(() => {
          this.version.set(version + 1);
          return this.image ? this.catalog.uploadImage(sku, this.image) : of(null);
        }),
        finalize(() => this.saving.set(false)),
      )
      .subscribe({
        next: () => {
          this.notifications.success(`Product ${sku} updated.`);

          if (!this.destroyRef.destroyed) {
            void this.router.navigateByUrl('/console/catalog');
          }
        },
        error: (error) => {
          const message = extractErrorMessage(error);

          if (this.destroyRef.destroyed) {
            this.notifications.error(`The changes to ${sku} were not fully saved. ${message}`);
            return;
          }

          this.errorMessage.set(message);
          this.conflict.set(error instanceof HttpErrorResponse && error.status === 409);
        },
      });
  }
}
