import { Address } from '../../customers/data/customers.models';

export const ORDER_STATES = ['Placed', 'AwaitingPayment', 'Paid', 'Shipped', 'Canceled'] as const;

export type OrderState = (typeof ORDER_STATES)[number];

export type CancellationReason =
  'OutOfStock' | 'PaymentExpired' | 'CanceledByCustomer' | 'CanceledByOperator';

export const ORDERS_TO_SHIP: { state: OrderState } = { state: 'Paid' };

export const ORDER_STATE_LABELS: Record<OrderState, string> = {
  Placed: 'Placed',
  AwaitingPayment: 'Awaiting payment',
  Paid: 'Paid',
  Shipped: 'Shipped',
  Canceled: 'Canceled',
};

export const CANCELLATION_REASON_LABELS: Record<CancellationReason, string> = {
  OutOfStock: 'Out of stock',
  PaymentExpired: 'Not paid in time',
  CanceledByCustomer: 'Canceled by the customer',
  CanceledByOperator: 'Canceled by an operator',
};

export function canBeShipped(state: OrderState): boolean {
  return state === 'Paid';
}

export function canBeCanceled(state: OrderState): boolean {
  return state !== 'Shipped' && state !== 'Canceled';
}

export interface OrderItem {
  sku: string;
  name: string;
  price: number;
  quantity: number;
}

export interface OrderDetails {
  id: string;
  number: string;
  customerId: string;
  state: OrderState;
  cancellationReason: CancellationReason | null;
  missingSkus: string[];
  items: OrderItem[];
  recipient: string;
  shippingAddress: Address;
  total: number;
  placedAt: string;
  paymentDeadline: string | null;
  stockReservedAt: string | null;
  paidAt: string | null;
  shippedAt: string | null;
  canceledAt: string | null;
}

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
