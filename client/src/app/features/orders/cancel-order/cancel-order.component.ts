import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { ButtonComponent } from '../../../shared/ui/button/button.component';

@Component({
  selector: 'app-cancel-order',
  imports: [ButtonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (asking()) {
      <div class="flex flex-wrap items-center gap-3">
        <span class="text-sm text-text">{{
          refunded() ? 'Cancel this order and refund the full amount?' : 'Cancel this order?'
        }}</span>
        <button
          app-button
          type="button"
          variant="danger"
          [loading]="canceling()"
          (click)="confirmed.emit()"
        >
          {{ refunded() ? 'Yes, cancel and refund' : 'Yes, cancel it' }}
        </button>
        <button
          app-button
          type="button"
          variant="ghost"
          [disabled]="canceling()"
          (click)="asking.set(false)"
        >
          Keep it
        </button>
      </div>
    } @else {
      <button app-button type="button" variant="secondary" (click)="asking.set(true)">
        {{ refunded() ? 'Cancel and refund' : 'Cancel order' }}
      </button>
    }
  `,
})
export class CancelOrderComponent {
  readonly canceling = input(false);
  readonly refunded = input(false);
  readonly confirmed = output<void>();

  protected readonly asking = signal(false);
}
