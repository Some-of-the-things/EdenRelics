import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';

export interface AdminOrder {
  id: string;
  status: string;
  total: number;
  createdAtUtc: string;
  customerEmail: string;
  customerName: string | null;
  items: AdminOrderItem[];
  isGift?: boolean;
  giftMessage?: string | null;
  giftTo?: string | null;
  shipName?: string | null;
  shippingAddress?: AdminOrderAddress | null;
  shippingMethod?: string | null;
}

export interface AdminOrderAddress {
  addressLine1: string | null;
  addressLine2: string | null;
  city: string | null;
  county: string | null;
  postcode: string | null;
  country: string | null;
}

/** The lines of an order's postal label (recipient name first), skipping blanks. Empty when there's no address. */
export function shippingLines(order: Pick<AdminOrder, 'shipName' | 'shippingAddress'>): string[] {
  const a = order.shippingAddress;
  if (!a) {
    return [];
  }
  return [order.shipName, a.addressLine1, a.addressLine2, a.city, a.county, a.postcode, a.country]
    .map((line) => line?.trim() ?? '')
    .filter((line) => line.length > 0);
}

export interface AdminOrderItem {
  productId: string;
  productName: string;
  unitPrice: number;
  quantity: number;
}

@Injectable({ providedIn: 'root' })
export class OrderAdminService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/orders`;

  getAll(): Observable<AdminOrder[]> {
    return this.http.get<AdminOrder[]>(`${this.apiUrl}/admin/all`);
  }

  updateStatus(id: string, status: string): Observable<AdminOrder> {
    return this.http.put<AdminOrder>(`${this.apiUrl}/admin/${id}/status`, { status });
  }

  sendInvoice(id: string, platform?: string): Observable<{ sentTo: string }> {
    return this.http.post<{ sentTo: string }>(`${this.apiUrl}/admin/${id}/send-invoice`, { platform });
  }

  previewInvoice(id: string, platform?: string): Observable<string> {
    const query = platform ? `?platform=${encodeURIComponent(platform)}` : '';
    return this.http.get(`${this.apiUrl}/admin/${id}/invoice-preview${query}`, { responseType: 'text' });
  }
}
