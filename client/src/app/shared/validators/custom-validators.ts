import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/** Catalog requires a price strictly > 0. Also used for
 *  Orders line-item price, which has no backend validator but shouldn't
 *  accept 0 either. */
export function pricePositive(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = control.value;
    if (value === null || value === undefined || value === '') return null;
    return Number(value) <= 0 ? { pricePositive: true } : null;
  };
}

/** Every quantity field on the backend is a C# `uint` — reject negatives,
 *  zero, and decimals before they're ever sent. */
export function quantityPositive(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = control.value;
    if (value === null || value === undefined || value === '') return null;
    const n = Number(value);
    return Number.isInteger(n) && n > 0 ? null : { quantityPositive: true };
  };
}

/** Like Validators.required, but spaces alone do not count, as on the server. */
export function notBlank(control: AbstractControl): ValidationErrors | null {
  return String(control.value ?? '').trim() === '' ? { required: true } : null;
}
