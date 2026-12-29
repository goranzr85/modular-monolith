import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { StockLabel } from '../data/availability.service';

const TEXT: Record<StockLabel, { text: string; classes: string }> = {
  InStock: { text: 'In stock', classes: 'bg-success-soft text-success' },
  FewLeft: { text: 'Only a few left', classes: 'bg-warning-soft text-warning' },
  OutOfStock: { text: 'Out of stock', classes: 'bg-danger-soft text-danger' },
};

@Component({
  selector: 'app-stock-label',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (view(); as v) {
      <span [class]="'inline-block rounded-full px-2 py-0.5 text-xs font-medium ' + v.classes">{{
        v.text
      }}</span>
    }
  `,
})
export class StockLabelComponent {
  readonly label = input<StockLabel | undefined>();
  protected readonly view = computed(() => {
    const label = this.label();
    return label ? TEXT[label] : null;
  });
}
