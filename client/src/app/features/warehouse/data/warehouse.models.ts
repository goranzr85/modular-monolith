export interface StockItem {
  sku: string;
  name: string;
  onHand: number;
  reserved: number;
  available: number;
}

export interface ReceiveStockRequest {
  quantity: number;
}

export interface ShipStockRequest {
  orderId: string;
  quantity: number;
}

export interface AdjustStockRequest {
  quantity: number;
  reason: string;
}
