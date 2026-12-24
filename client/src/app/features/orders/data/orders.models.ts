export const ORDER_STATES = ['Placed', 'AwaitingPayment', 'Paid', 'Shipped', 'Canceled'] as const;

export type OrderState = (typeof ORDER_STATES)[number];

export type CancellationReason = 'OutOfStock' | 'PaymentExpired' | 'CanceledByCustomer' | 'CanceledByOperator';

export const ORDER_STATE_LABELS: Record<OrderState, string> = {
  Placed: 'Placed',
  AwaitingPayment: 'Awaiting payment',
  Paid: 'Paid',
  Shipped: 'Shipped',
  Canceled: 'Canceled',
};

export interface OrderListItem {
  id: string;
  number: string;
  state: OrderState;
  cancellationReason: CancellationReason | null;
  recipient: string;
  total: number;
  placedAt: string;
  paymentDeadline: string | null;
}
