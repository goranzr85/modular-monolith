export interface Address {
  street: string;
  city: string;
  state: string;
  zip: string;
}

export interface CustomerListItem {
  id: string;
  firstName: string;
  middleName: string | null;
  lastName: string;
  email: string;
  phone: string | null;
}

export interface CustomerDetails extends CustomerListItem {
  shippingAddress: Address;
}
