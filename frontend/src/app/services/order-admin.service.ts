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
  /** When an admin hold on this order's pieces for its buyer ends, if there is one. */
  heldUntilUtc?: string | null;
}

export interface AdminOrderAddress {
  addressLine1: string | null;
  addressLine2: string | null;
  city: string | null;
  county: string | null;
  postcode: string | null;
  country: string | null;
}

/** Orders filter: 'sales' (the default) is every order except unpaid checkouts; 'all' includes them. */
export type OrderFilter = 'sales' | 'all' | string;

/**
 * A "Pending" order is a checkout the buyer opened but never paid for: the order is saved before
 * they reach Stripe. Those aren't sales, so the default view leaves them out.
 */
export function filterOrders(orders: AdminOrder[], filter: OrderFilter): AdminOrder[] {
  if (filter === 'all') {
    return orders;
  }
  if (filter === 'sales') {
    return orders.filter((o) => o.status !== 'Pending');
  }
  return orders.filter((o) => o.status === filter);
}

/** A yyyy-MM-dd date `days` after `from`, in the admin's local time: the hold picker's default. */
export function holdDateFromNow(days: number, from: Date = new Date()): string {
  const d = new Date(from.getFullYear(), from.getMonth(), from.getDate() + days);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

/** A hold picked as a date runs to the end of that day (local time), as an ISO instant. Null if the date is invalid. */
export function holdEndIso(date: string): string | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date);
  if (!match) {
    return null;
  }
  const end = new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]), 23, 59, 0);
  return Number.isNaN(end.getTime()) ? null : end.toISOString();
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

  /** Keep this order's pieces for its buyer until `untilUtc` (ISO): nobody else can buy them meanwhile. */
  hold(id: string, untilUtc: string): Observable<AdminOrder> {
    return this.http.post<AdminOrder>(`${this.apiUrl}/admin/${id}/hold`, { untilUtc });
  }

  releaseHold(id: string): Observable<AdminOrder> {
    return this.http.delete<AdminOrder>(`${this.apiUrl}/admin/${id}/hold`);
  }

  sendInvoice(id: string, platform?: string): Observable<{ sentTo: string }> {
    return this.http.post<{ sentTo: string }>(`${this.apiUrl}/admin/${id}/send-invoice`, { platform });
  }

  previewInvoice(id: string, platform?: string): Observable<string> {
    const query = platform ? `?platform=${encodeURIComponent(platform)}` : '';
    return this.http.get(`${this.apiUrl}/admin/${id}/invoice-preview${query}`, { responseType: 'text' });
  }
}
