export interface ProductListItem {
  sku: string;
  name: string;
  price: number;
  imageUrl: string | null;
}

export interface ProductDetails extends ProductListItem {
  description: string;
  version: number;
}

export interface CreateProductRequest {
  sku: string;
  name: string;
  description: string;
  price: number;
}

export interface ChangeProductRequest {
  name: string;
  description: string;
  price: number;
  version: number;
}
