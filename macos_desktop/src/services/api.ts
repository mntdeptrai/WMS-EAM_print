import { invoke } from '@tauri-apps/api/core';
import type {
  AccountInfo,
  AppConfig,
  GoodsDelivery,
  InboundReceipt,
  InventoryBalance,
  SalesOrder,
  StocktakeSession,
  WmsAsset,
  WmsCoupon,
  WmsCustomer,
  WmsItem,
} from '../types';

interface RawApiResponse {
  ok: boolean;
  status: number;
  body: string;
}

const DEFAULT_API_URL = 'http://221.132.21.178:8088/api/v1';

export function loadAppConfig(): AppConfig {
  try {
    const raw = localStorage.getItem('wms_macos_config');
    if (raw) {
      const parsed = JSON.parse(raw) as Partial<AppConfig>;
      return {
        apiUrl: parsed.apiUrl || DEFAULT_API_URL,
        vatPercent: typeof parsed.vatPercent === 'number' ? parsed.vatPercent : 8,
        storeName: parsed.storeName || 'WMS & EAM',
      };
    }
  } catch {
  }
  return { apiUrl: DEFAULT_API_URL, vatPercent: 8, storeName: 'WMS & EAM' };
}

export function saveAppConfig(cfg: AppConfig): void {
  localStorage.setItem('wms_macos_config', JSON.stringify(cfg));
}

async function request<T>(method: string, endpoint: string, body?: unknown): Promise<T> {
  const cfg = loadAppConfig();
  const payload = body !== undefined ? JSON.stringify(body) : null;
  let res: RawApiResponse;

  try {
    res = await invoke<RawApiResponse>('api_request', {
      method,
      baseUrl: cfg.apiUrl,
      endpoint,
      body: payload,
    });
  } catch {
    const base = cfg.apiUrl.replace(/\/+$/, '');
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
    for (const key of ['items', 'data', 'rows', 'results', 'accounts', 'orders', 'receipts', 'deliveries']) {
      if (Array.isArray(obj[key])) return obj[key] as T[];
    }
  }
  return [];
}

export const api = {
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
    return request('POST', '/items', item);
  },

  async updateItem(id: string, item: Partial<WmsItem>): Promise<unknown> {
    return request('PUT', `/items/${encodeURIComponent(id)}`, item);
  },

  async deleteItem(id: string): Promise<unknown> {
    return request('DELETE', `/items/${encodeURIComponent(id)}`);
  },

  async batchCreateItems(items: Array<Partial<WmsItem>>): Promise<unknown> {
    return request('POST', '/items/batch', items);
  },

  async getAssets(): Promise<WmsAsset[]> {
    return unwrapArray<WmsAsset>(await request('GET', '/assets'));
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

  async deleteStocktake(id: string): Promise<unknown> {
    return request('DELETE', `/stocktakes/${encodeURIComponent(id)}`);
  },

  async getCustomers(): Promise<WmsCustomer[]> {
    return unwrapArray<WmsCustomer>(await request('GET', '/customers'));
  },

  async createCustomer(payload: Partial<WmsCustomer>): Promise<unknown> {
    return request('POST', '/customers', payload);
  },

  async deleteCustomer(id: string): Promise<unknown> {
    return request('DELETE', `/customers/${encodeURIComponent(id)}`);
  },

  async getCoupons(): Promise<WmsCoupon[]> {
    return unwrapArray<WmsCoupon>(await request('GET', '/coupons'));
  },

  async createCoupon(payload: Partial<WmsCoupon>): Promise<unknown> {
    return request('POST', '/coupons', payload);
  },

  async deleteCoupon(id: string): Promise<unknown> {
    return request('DELETE', `/coupons/${encodeURIComponent(id)}`);
  },

  async getAccounts(): Promise<AccountInfo[]> {
    return unwrapArray<AccountInfo>(await request('GET', '/accounts'));
  },

  async createAccount(payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', '/accounts', payload);
  },

  async deleteAccount(id: string): Promise<unknown> {
    return request('DELETE', `/accounts/${encodeURIComponent(id)}`);
  },

  async posCheckout(payload: Record<string, unknown>): Promise<unknown> {
    return request('POST', '/pos/checkout', payload);
  },

  async getInventoryBalances(): Promise<InventoryBalance[]> {
    return unwrapArray<InventoryBalance>(await request('GET', '/inventory-balances'));
  },

  async getSalesOrders(): Promise<SalesOrder[]> {
    return unwrapArray<SalesOrder>(await request('GET', '/sales-orders'));
  },
};
