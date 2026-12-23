import { invoke } from '@tauri-apps/api/core';
import type {
  AccountInfo,
  AppConfig,
  GoodsDelivery,
  InboundOrder,
  InboundReceipt,
  InventoryBalance,
  InventoryTrendPoint,
  SalesOrder,
  SalesReturnRecord,
  StocktakeDetail,
  StocktakeSession,
  WmsAsset,
  WmsBin,
  WmsCoupon,
  WmsCustomer,
  WmsItem,
  WmsSupplier,
  WmsWarehouse,
} from '../types';

interface RawApiResponse {
  ok: boolean;
  status: number;
  body: string;
}

const DEFAULT_API_URL = 'http://221.132.21.178:8088/api/v1';

export const DEFAULT_APP_CONFIG: AppConfig = {
  apiUrl: DEFAULT_API_URL,
  vatPercent: 8,
  storeName: 'WMS & EAM',
  bankBin: '',
  bankShortName: '',
  bankAccountNo: '',
  bankAccountName: '',
  salesChannel: 'NONE',
  channelDomain: '',
  channelClientId: '',
  channelSecret: '',
  channelBranch: '',
  rfidReaderPort: 'AUTO',
  rfidScannerPort: 'AUTO',
  rfidPowerDbm: 30,
  rfidRssiFilter: 0,
  rfidBeep: true,
};

export function loadAppConfig(): AppConfig {
  try {
    const raw = localStorage.getItem('wms_macos_config');
    if (raw) {
      const parsed = JSON.parse(raw) as Partial<AppConfig>;
      return {
        ...DEFAULT_APP_CONFIG,
        ...parsed,
        apiUrl: parsed.apiUrl || DEFAULT_API_URL,
        vatPercent: typeof parsed.vatPercent === 'number' ? parsed.vatPercent : 8,
        storeName: parsed.storeName || 'WMS & EAM',
      };
    }
  } catch {
  }
  return { ...DEFAULT_APP_CONFIG };
}

export function saveAppConfig(cfg: AppConfig): void {
  localStorage.setItem('wms_macos_config', JSON.stringify(cfg));
}

async function request<T>(method: string, endpoint: string, body?: unknown, customBaseUrl?: string): Promise<T> {
  const cfg = loadAppConfig();
  const baseUrl = (customBaseUrl || cfg.apiUrl).trim();
  const payload = body !== undefined ? JSON.stringify(body) : null;
  let res: RawApiResponse;

  try {
    res = await invoke<RawApiResponse>('api_request', {
      method,
      baseUrl,
      endpoint,
      body: payload,
    });
  } catch {
    const base = baseUrl.replace(/\/+$/, '');
    const path = endpoint.startsWith('/') ? endpoint : `/${endpoint}`;
    const r = await fetch(`${base}${path}`, {
      method,
      headers: payload ? { 'Content-Type': 'application/json' } : undefined,
      body: payload ?? undefined,
    });
    res = { ok: r.ok, status: r.status, body: await r.text() };
  }

  let parsed: unknown = null;
  if (res.body) {
    try {
      parsed = JSON.parse(res.body);
    } catch {
      parsed = res.body;
    }
  }

  if (!res.ok) {
    const msg =
      parsed && typeof parsed === 'object' && ('error' in parsed || 'message' in parsed)
        ? String((parsed as Record<string, unknown>).error ?? (parsed as Record<string, unknown>).message)
        : `HTTP ${res.status}`;
    throw new Error(msg);
  }

  return parsed as T;
}

function unwrapArray<T>(data: unknown): T[] {
  if (Array.isArray(data)) return data as T[];
  if (data && typeof data === 'object') {
    const obj = data as Record<string, unknown>;
    for (const key of [
      'items',
      'data',
      'rows',
      'results',
      'accounts',
      'orders',
      'receipts',
      'deliveries',
      'suppliers',
      'warehouses',
      'bins',
      'returns',
      'trend',
      'points',
    ]) {
      if (Array.isArray(obj[key])) return obj[key] as T[];
    }
  }
  return [];
}

export const api = {
  async ping(baseUrl?: string): Promise<boolean> {
    await request('GET', '/accounts/has-any', undefined, baseUrl);
    return true;
  },

  async hasAnyAccount(baseUrl?: string): Promise<boolean> {
    const res = await request<Record<string, unknown>>('GET', '/accounts/has-any', undefined, baseUrl);
    if (typeof res?.has_accounts === 'boolean') return res.has_accounts;
    if (typeof res?.hasAny === 'boolean') return res.hasAny;
    return true;
  },

  async setupAdmin(username: string, fullName: string, password: string): Promise<AccountInfo> {
    const res = await request<Record<string, unknown>>('POST', '/accounts/setup-admin', {
      username,
      full_name: fullName,
      password,
    });
    const acc = (res.account ?? res.user ?? res) as AccountInfo;
    if (!acc || !acc.username) {
      throw new Error(String(res.error ?? res.message ?? 'Không thể tạo tài khoản quản trị.'));
    }
    return acc;
  },

  async login(username: string, password: string): Promise<AccountInfo> {
    const res = await request<Record<string, unknown>>('POST', '/accounts/login', { username, password });
    const acc = (res.account ?? res.user ?? res) as AccountInfo;
    if (!acc || !acc.username) {
      throw new Error(String(res.error ?? res.message ?? 'Đăng nhập thất bại.'));
    }
    return acc;
  },

  async getItems(): Promise<WmsItem[]> {
    return unwrapArray<WmsItem>(await request('GET', '/items'));
  },

  async createItem(item: Partial<WmsItem>): Promise<unknown> {
    return request('POST', '/items', {
      sku: item.sku,
      barcode: item.barcode || item.sku,
      name: item.name,
      retail_price: item.retail_price ?? 0,
      unit: item.unit || 'Cái',
      image_url: item.image_url || '',
    });
  },

  async updateItem(id: string, item: Partial<WmsItem>): Promise<unknown> {
    return request('PUT', `/items/${encodeURIComponent(id)}`, {
      sku: item.sku,
      barcode: item.barcode || item.sku,
      name: item.name,
      retail_price: item.retail_price ?? 0,
      unit: item.unit || 'Cái',
      image_url: item.image_url || '',
    });
  },

  async deleteItem(id: string): Promise<unknown> {
    return request('DELETE', `/items/${encodeURIComponent(id)}`);
  },

  async batchCreateItems(items: Array<Partial<WmsItem>>): Promise<unknown> {
    return request(
      'POST',
      '/items/batch',
      items.map((item) => ({
        sku: item.sku,
        barcode: item.barcode || item.sku,
        name: item.name,
        retail_price: item.retail_price ?? 0,
        unit: item.unit || 'Cái',
        image_url: item.image_url || '',
      }))
    );
  },

  async getAssets(): Promise<WmsAsset[]> {
    return unwrapArray<WmsAsset>(await request('GET', '/assets'));
  },

  async getSuppliers(): Promise<WmsSupplier[]> {
    return unwrapArray<WmsSupplier>(await request('GET', '/suppliers'));
  },

  async createSupplier(payload: { code: string; name: string; phone?: string; address?: string }): Promise<unknown> {
    return request('POST', '/suppliers', payload);
  },

  async getWarehouses(): Promise<WmsWarehouse[]> {
    return unwrapArray<WmsWarehouse>(await request('GET', '/warehouses'));
  },

  async getBins(warehouseId?: string): Promise<WmsBin[]> {
    const q = warehouseId ? `?warehouse_id=${encodeURIComponent(warehouseId)}` : '';
    return unwrapArray<WmsBin>(await request('GET', `/bins${q}`));
  },

  async createBin(payload: { warehouse_id?: string; rack_id?: string; code: string; name?: string }): Promise<unknown> {
    return request('POST', '/bins', payload);
  },

  async getInboundOrders(): Promise<InboundOrder[]> {
    return unwrapArray<InboundOrder>(await request('GET', '/inbound-orders'));
  },

  async createInboundOrder(payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', '/inbound-orders', payload);
  },

  async deleteInboundOrder(id: string): Promise<unknown> {
    return request('DELETE', `/inbound-orders/${encodeURIComponent(id)}`);
  },

  async getInboundReceipts(): Promise<InboundReceipt[]> {
    return unwrapArray<InboundReceipt>(await request('GET', '/inbound-receipts'));
  },

  async createInboundReceipt(payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', '/inbound-receipts', payload);
  },

  async deleteInboundReceipt(id: string): Promise<unknown> {
    return request('DELETE', `/inbound-receipts/${encodeURIComponent(id)}`);
  },

  async getGoodsDeliveries(): Promise<GoodsDelivery[]> {
    return unwrapArray<GoodsDelivery>(await request('GET', '/goods-deliveries'));
  },

  async createGoodsDelivery(payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', '/goods-deliveries', payload);
  },

  async dispatchGoodsDelivery(id: string, payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', `/goods-deliveries/${encodeURIComponent(id)}/dispatch`, payload);
  },

  async deleteGoodsDelivery(id: string): Promise<unknown> {
    return request('DELETE', `/goods-deliveries/${encodeURIComponent(id)}`);
  },

  async getStocktakes(): Promise<StocktakeSession[]> {
    return unwrapArray<StocktakeSession>(await request('GET', '/stocktakes'));
  },

  async getStocktakeDetail(id: string): Promise<StocktakeDetail> {
    const res = await request<Record<string, unknown>>('GET', `/stocktakes/${encodeURIComponent(id)}`);
    return ((res?.data ?? res) as StocktakeDetail) || { id };
  },

  async deleteStocktake(id: string): Promise<unknown> {
    return request('DELETE', `/stocktakes/${encodeURIComponent(id)}`);
  },

  async getCustomers(): Promise<WmsCustomer[]> {
    return unwrapArray<WmsCustomer>(await request('GET', '/customers'));
  },

  async createCustomer(payload: Partial<WmsCustomer>): Promise<WmsCustomer | Record<string, unknown>> {
    return request('POST', '/customers', payload);
  },

  async updateCustomer(id: string, payload: Partial<WmsCustomer>): Promise<unknown> {
    return request('PUT', `/customers/${encodeURIComponent(id)}`, payload);
  },

  async deleteCustomer(id: string): Promise<unknown> {
    return request('DELETE', `/customers/${encodeURIComponent(id)}`);
  },

  async getCoupons(): Promise<WmsCoupon[]> {
    return unwrapArray<WmsCoupon>(await request('GET', '/coupons'));
  },

  async createCoupon(payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', '/coupons', payload);
  },

  async updateCoupon(id: string, payload: Record<string, unknown>): Promise<unknown> {
    return request('PUT', `/coupons/${encodeURIComponent(id)}`, payload);
  },

  async deleteCoupon(id: string): Promise<unknown> {
    return request('DELETE', `/coupons/${encodeURIComponent(id)}`);
  },

  async validateCoupon(payload: {
    code: string;
    items: Array<Record<string, unknown>>;
    customer_id?: string;
  }): Promise<{ valid?: boolean; code?: string; discount_amount?: number; error?: string }> {
    return request('POST', '/coupons/validate', payload);
  },

  async getBestCoupon(payload: {
    items: Array<Record<string, unknown>>;
    customer_id?: string;
  }): Promise<{ found?: boolean; code?: string; discount_amount?: number }> {
    return request('POST', '/coupons/best', payload);
  },

  async getAccounts(): Promise<AccountInfo[]> {
    return unwrapArray<AccountInfo>(await request('GET', '/accounts'));
  },

  async createAccount(payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', '/accounts', payload);
  },

  async updateAccount(id: string, payload: Record<string, unknown>): Promise<unknown> {
    return request('PUT', `/accounts/${encodeURIComponent(id)}`, payload);
  },

  async deleteAccount(id: string): Promise<unknown> {
    return request('DELETE', `/accounts/${encodeURIComponent(id)}`);
  },

  async posCheckout(payload: {
    items: Array<{
      item_id: string;
      sku: string;
      name: string;
      quantity: number;
      unit_price: number;
      epcs: string[];
    }>;
    total_amount: number;
    customer_id: string;
    customer_name: string;
    coupon_code: string;
    account_id: string;
    salesperson_name: string;
    vat_percent: number;
    payment_method: string;
  }): Promise<Record<string, unknown>> {
    return request('POST', '/pos/checkout', payload);
  },

  async posReturn(payload: {
    items: Array<{
      item_id: string;
      sku: string;
      name: string;
      quantity: number;
      unit_price: number;
      epcs: string[];
    }>;
    total_amount: number;
    reason: string;
    account_id: string;
    salesperson_name: string;
  }): Promise<unknown> {
    return request('POST', '/pos/return', payload);
  },

  async getSalesReturns(): Promise<SalesReturnRecord[]> {
    return unwrapArray<SalesReturnRecord>(await request('GET', '/sales-returns'));
  },

  async getInventoryBalances(): Promise<InventoryBalance[]> {
    return unwrapArray<InventoryBalance>(await request('GET', '/inventory-balances'));
  },

  async getInventoryTrend(mode: '7d' | '30d' | '6m' = '7d'): Promise<InventoryTrendPoint[]> {
    try {
      return unwrapArray<InventoryTrendPoint>(await request('GET', `/reports/inventory-trend?mode=${mode}`));
    } catch {
      return [];
    }
  },

  async getSalesOrders(startDate?: string, endDate?: string): Promise<SalesOrder[]> {
    const params: string[] = [];
    if (startDate) params.push(`start_date=${encodeURIComponent(startDate)}`);
    if (endDate) params.push(`end_date=${encodeURIComponent(endDate)}`);
    const q = params.length > 0 ? `?${params.join('&')}` : '';
    return unwrapArray<SalesOrder>(await request('GET', `/sales-orders${q}`));
  },
};

export function getItemPrice(item: WmsItem): number {
  return Number(item.retail_price ?? item.selling_price ?? 0) || 0;
}

export function formatMoney(n: number | undefined | null): string {
  return `${Math.round(Number(n || 0)).toLocaleString('vi-VN')} đ`;
}

export function formatNumber(n: number | undefined | null): string {
  return Math.round(Number(n || 0)).toLocaleString('vi-VN');
}

export function formatDateTime(raw?: string | null): string {
  if (!raw) return '—';
  const d = new Date(raw);
  if (Number.isNaN(d.getTime())) return raw;
  const pad = (v: number) => String(v).padStart(2, '0');
  return `${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
