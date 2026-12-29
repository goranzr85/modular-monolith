import { OrderState } from '../../orders/data/orders.models';

export type PaymentStatus = 'AwaitingPayment' | 'Paid' | 'Canceled';

export type RefundStatus = 'Pending' | 'Completed' | 'Failed';

export const PAYMENT_STATUS_LABELS: Record<PaymentStatus, string> = {
  AwaitingPayment: 'Not paid yet',
  Paid: 'Paid',
  Canceled: 'Canceled, nothing was charged',
};

export const REFUND_STATUS_LABELS: Record<RefundStatus, string> = {
  Pending: 'On its way',
  Completed: 'Completed',
  Failed: 'Failed, settle it by hand',
};

export interface PaymentDetails {
  id: string;
  orderId: string;
  amount: number;
  status: PaymentStatus;
  paidAt: string | null;
  refundStatus: RefundStatus | null;
  refundCompletedAt: string | null;
  refundFailedAt: string | null;
  stripePublishableKey?: string | null;
}

export interface PaymentListItem {
  id: string;
  orderId: string;
  amount: number;
  status: PaymentStatus;
  paidAt: string | null;
  refundStatus: RefundStatus | null;
  refundFailedAt: string | null;
}

export function isRefundOpen(payment: PaymentDetails | null, orderState: OrderState): boolean {
  if (orderState !== 'Canceled' || payment === null) {
    return false;
  }

  return (
    payment.refundStatus === 'Pending' ||
    (payment.refundStatus === null && payment.status !== 'Canceled')
  );
}
